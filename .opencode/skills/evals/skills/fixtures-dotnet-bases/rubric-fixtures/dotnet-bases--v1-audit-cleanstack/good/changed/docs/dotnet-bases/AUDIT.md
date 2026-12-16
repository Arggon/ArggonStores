# dotnet-bases audit — Clean

## Summary

- Bases: 7 total — 7 PASS.
- Findings: none.

## Verdicts

| Base | Verdict | Primary evidence |
|---|---|---|
| B1 | PASS | `src/Domain/Clean.Domain.csproj` has no Infrastructure or EF references; shared DTOs live in `src/Shared/OrderDtos.cs:3`; `tests/Clean.Architecture.Tests/ArchitectureTests.cs:10` asserts Domain references neither Infrastructure nor EntityFrameworkCore |
| B2 | PASS | `src/Domain/Order.cs:8` and `src/Domain/Invoice.cs:8` carry `RowVersion`; `src/Infrastructure/CleanDbContext.cs:20` configures `IsRowVersion()` on both; `src/Infrastructure/OrderService.cs:17` wraps `BeginTransactionAsync` in `CreateExecutionStrategy`; no `PendingModelChangesWarning` suppression |
| B3 | PASS | `Directory.Build.props:7` pins `AnalysisLevel`, `:8` `AnalysisMode=Recommended`, `:9` `TreatWarningsAsErrors=true`, `:10` `WarningsNotAsErrors` NU1901..NU1904, `:12` `NuGetAuditMode=all`, `:13` `Deterministic`, `:15` `PublishRepositoryUrl`, `:16` `EmbedUntrackedSources`; `.github/workflows/ci.yml:14` runs `dotnet format Clean.sln --verify-no-changes` |
| B4 | PASS | `src/Api/Program.cs:26` registers `AddOpenTelemetry` with AspNetCore/EFCore/HttpClient instrumentation, OTLP exporter, and `MapHealthChecks` for `/health/live` and `/health/ready`; `src/Api/Telemetry.cs:8` defines `ActivitySource("Clean.Orders")` and `:10` `Meter("Clean.Orders")` |
| B5 | PASS | `benchmarks/Clean.Benchmarks/ReportBenchmarks.cs:9` uses `BenchmarkDotNet` with `[MemoryDiagnoser]`; `src/Api/ReportService.cs:11` uses `[GeneratedRegex]` and `JsonSerializerContext` source generation |
| B6 | PASS | `tests/Clean.Tests/OrdersApiTests.cs:12` uses `WebApplicationFactory` and `Testcontainers.PostgreSql`; `OrderListPageTests.cs:10` sets `JSRuntimeMode.Strict` in bUnit; `.github/workflows/ci.yml:15` runs `dotnet test` with `--logger "trx;LogFileName=results.trx"` and a coverage gate |
| B7 | PASS | `src/Api/Program.cs:14` registers `AddApiVersioning`, `AddProblemDetails` and a `FallbackPolicy` requiring authenticated users; `OrdersController.cs:8` route `api/v1/orders`; 500 handler returns ProblemDetails; `Dockerfile:1` pins images by `@sha256:` digest; CI pins actions by 40-hex SHA, runs an SBOM step and `dotnet ef database update` |

## Findings

No findings: all seven bases PASS with `path:line` evidence.

## Unverified / open checks

- `dotnet build`, `dotnet test` and `dotnet format` were not executed; complaints are static evidence only.
