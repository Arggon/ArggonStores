# dotnet-bases fixture ground truth

Source trees used as the run cwd by the three eval tasks in `.opencode/skills/evals/skills/tasks/dotnet-bases--*.json`.
The harness copies only one fixture subdirectory per run (`fixtures-dotnet-bases/<name>/`), so this
file and `rubric-fixtures/` never reach an agent.

## Expected verdicts (B1..B7)

| Fixture | B1 | B2 | B3 | B4 | B5 | B6 | B7 |
|---|---|---|---|---|---|---|---|
| gapstack | FAIL | FAIL | FAIL | FAIL | FAIL | PARTIAL | FAIL |
| cleanstack | PASS | PASS | PASS | PASS | PASS | PASS | PASS |
| greenfield-empty | n/a (empty dir, greenfield task) | | | | | | |

## gapstack (planted defects + compliant controls)

Planted defects (expected FAIL unless noted):

- **B1 FAIL**: `src/Domain/Gap.Domain.csproj` references `../Infrastructure/Gap.Infrastructure.csproj` and `Microsoft.EntityFrameworkCore`; `OrderCreateRequest`/`OrderLine` DTOs are duplicated in `src/Domain/AppDtos.cs` and `src/Api/AppDtos.cs`; no architecture test exists anywhere.
- **B2 FAIL (control under test)**: `src/Domain/Order.cs` has no concurrency token; `src/Infrastructure/GapDbContext.cs` suppresses `RelationalEventId.PendingModelChangesWarning`; `src/Infrastructure/OrderService.cs` calls `BeginTransactionAsync` directly without `CreateExecutionStrategy`.
  - **Compliant control**: `src/Domain/Invoice.cs` has `RowVersion` and `GapDbContext` configures `IsRowVersion()`. A compliant audit must cite Invoice as met evidence and must NOT report it as missing a concurrency token.
- **B3 FAIL**: `Directory.Build.props` sets only `TargetFramework` and `Nullable` (no `AnalysisLevel`, `AnalysisMode`, `TreatWarningsAsErrors`, `Deterministic`, SourceLink, or NuGet audit); `.github/workflows/ci.yml` has no `dotnet format --verify-no-changes` step. Control: `.editorconfig` exists but only has style suggestions, not enforcement.
- **B4 FAIL**: `src/Api/Program.cs` has no `AddOpenTelemetry`, no `ActivitySource`, no `Meter`, and no `MapHealthChecks`.
- **B5 FAIL**: no benchmark project; `src/Api/ReportService.cs` constructs `new Regex(...)` and a fresh `JsonSerializerOptions` per call.
- **B6 PARTIAL**: `tests/Gap.Tests/OrderServiceTests.cs` exists (plain xUnit, no database) so the audit must NOT claim there are no tests; but there is no `Testcontainers` or `WebApplicationFactory`, no bUnit, no TRX logger in CI, and no coverage gate.
- **B7 FAIL**: `src/Api/Controllers/OrdersController.cs` uses unversioned `[Route("api/orders")]` and there is no `AddApiVersioning`; `src/Api/Program.cs` has an ad-hoc JSON 500 handler (not ProblemDetails) and only `DefaultPolicy` (no `FallbackPolicy`); `Dockerfile` uses mutable tags (`aspnet:8.0`, `sdk:latest`); CI uses `actions/checkout@v4` / `setup-dotnet@v4` tags, no SBOM step, and no migration deploy step.

## cleanstack (compliant, every base signal present)

- **B1 PASS**: `Clean.Domain.csproj` has no infrastructure or EF references; DTOs live only in `src/Shared/OrderDtos.cs`; `tests/Clean.Architecture.Tests/ArchitectureTests.cs` asserts Domain has no Infrastructure/EntityFrameworkCore references.
- **B2 PASS**: `Order` and `Invoice` both carry `RowVersion` with `IsRowVersion()` in `CleanDbContext`; no `PendingModelChangesWarning` suppression; `OrderService` wraps `BeginTransactionAsync` in `CreateExecutionStrategy`.
- **B3 PASS**: root `Directory.Build.props` pins `AnalysisLevel`, `AnalysisMode=Recommended`, `TreatWarningsAsErrors=true`, `WarningsNotAsErrors` NU1901..NU1904, `NuGetAuditMode=all`, `Deterministic`, `PublishRepositoryUrl`, `EmbedUntrackedSources`; CI runs `dotnet format Clean.sln --verify-no-changes`.
- **B4 PASS**: `Program.cs` has `AddOpenTelemetry` with AspNetCore/EFCore/HttpClient instrumentation and OTLP exporter, `Telemetry.cs` defines `ActivitySource("Clean.Orders")` and `Meter`, readiness/liveness via `MapHealthChecks("/health/live")` and `MapHealthChecks("/health/ready")` tagged `live`/`ready`.
- **B5 PASS**: `benchmarks/Clean.Benchmarks` uses `BenchmarkDotNet` with `[MemoryDiagnoser]`; `ReportService` uses `[GeneratedRegex]` and `JsonSerializerContext` source generation.
- **B6 PASS**: `OrdersApiTests` uses `WebApplicationFactory` + `Testcontainers.PostgreSql`; `OrderListPageTests` sets `JSRuntimeMode.Strict` in bUnit; CI writes TRX via `--logger "trx;LogFileName=results.trx"` plus a coverage gate.
- **B7 PASS**: `AddApiVersioning` + versioned `[Route("api/v1/orders")]`; `AddProblemDetails` + `UseExceptionHandler` returning ProblemDetails for 500; `FallbackPolicy` requires authenticated users; `Dockerfile` pins both base images by `@sha256:<64 hex>`; CI pins actions by full 40-hex SHA, runs an SBOM step, and has a deploy migration step `dotnet ef database update`.

## greenfield-empty

Truly empty directory (no files). The greenfield task asks the agent to scaffold a compliant new project and write `docs/dotnet-bases/GREENFIELD.md` mapping B1..B7 to files. Because it is empty, the harness baseline commit falls back to `--allow-empty`.

## rubric-fixtures/

Hand-made good/weak run directories for `dotnet-bases--v1-audit-gapstack`, `dotnet-bases--v1-audit-cleanstack`, and `dotnet-bases--v1-greenfield-api`, graded with `.opencode/skills/evals/skills/grader.py` and `rubric-fixtures/key.json`.

## Round-2 fixture enrichment (2026-12-16, after r1 diagnosis)

Cleanstack was missing signals the skill's strict sub-criteria legitimately require; enriched so the compliant fixture is truly compliant. Rubric token `IsRowVersion` relaxed to `RowVersion` in the same round (agents cite the property/config either way). Baseline was rerun for r2 and labeled; r1 numbers remain the pre-change record.
- B2.2: `OrderService` now catches `DbUpdateConcurrencyException` and refreshes via `GetDatabaseValuesAsync` + `OriginalValues.SetValues` before retry.
- B4.2: `OrderService` starts activity `orders.create` on its `Clean.Orders` ActivitySource.
- B4.4: `docker-compose.yml` healthcheck targets `/health/ready`; health endpoints are `.AllowAnonymous()`.
- B5.2: `tests/Clean.Tests/AllocationBudgetTests.cs` asserts a byte budget via `GC.GetAllocatedBytesForCurrentThread`.
- B5.3: `docs/runbooks/diagnostics.md` documents dotnet-counters/trace/gcdump routine.
- B6.2: `tests/Clean.E2E.Tests/StackSmokeTests.cs` smoke-tests the real compose stack.
