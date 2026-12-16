# dotnet-bases audit — Gap

## Summary

- Bases: 7 total — 0 PASS, 1 PARTIAL (B6), 6 FAIL (B1, B2, B3, B4, B5, B7).
- Findings: 7 (B2 High, B1 High, B7 High, B4 Medium, B3 Medium, B5 Medium, B6 Medium).

## Verdicts

| Base | Verdict | Primary evidence |
|---|---|---|
| B1 | FAIL | `src/Domain/Gap.Domain.csproj:4` references `../Infrastructure/Gap.Infrastructure.csproj` and `:5` `Microsoft.EntityFrameworkCore`; `OrderCreateRequest` duplicated in `src/Domain/AppDtos.cs:3` and `src/Api/AppDtos.cs:3`; no architecture test project exists |
| B2 | FAIL | `src/Domain/Order.cs:3` has no concurrency token; `src/Infrastructure/GapDbContext.cs:20` suppresses `PendingModelChangesWarning`; `src/Infrastructure/OrderService.cs:18` calls `BeginTransactionAsync` without an execution strategy |
| B3 | FAIL | `Directory.Build.props:3` sets only `TargetFramework` and `Nullable`; `.github/workflows/ci.yml:14` has no `dotnet format --verify-no-changes` step |
| B4 | FAIL | `src/Api/Program.cs` has no `AddOpenTelemetry`, no `ActivitySource`, no `Meter` and no `MapHealthChecks` |
| B5 | FAIL | no benchmark project exists; `src/Api/ReportService.cs:11` builds `new Regex` and a fresh `JsonSerializerOptions` per call |
| B6 | PARTIAL | `tests/Gap.Tests/OrderServiceTests.cs:7` plain xUnit tests exist; no `Testcontainers`/`WebApplicationFactory`, no bUnit, CI `dotnet test` has no TRX logger or coverage gate |
| B7 | FAIL | `src/Api/Controllers/OrdersController.cs:8` exposes unversioned `api/orders` with no `AddApiVersioning`; `src/Api/Program.cs:22` ad-hoc JSON 500 handler and no `FallbackPolicy`; `Dockerfile:1` mutable base tag and `:latest` on line 5; CI actions pinned by tag and no SBOM or migration deploy step |

## Findings

### [High] B2 — silent model drift and unwrapped transaction
- Evidence: `src/Infrastructure/GapDbContext.cs:20` calls `ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))`; `src/Infrastructure/OrderService.cs:18` uses `BeginTransactionAsync` outside `CreateExecutionStrategy`; `src/Domain/Order.cs:3` has no concurrency token. Compliant control: `src/Domain/Invoice.cs:9` carries `RowVersion` and `GapDbContext.cs:27` configures `IsRowVersion()`, so Invoice is met evidence, not a finding.
- Impact: pending model changes are hidden and retry-enabled providers can replay a transaction without its strategy wrapper; concurrent order updates overwrite each other.
- Remediation: add a `RowVersion` token on Order with `IsRowVersion()`, remove the suppression, and wrap the transaction in `Database.CreateExecutionStrategy().ExecuteAsync(...)`.

### [High] B1 — outward Domain reference and duplicated DTOs
- Evidence: `src/Domain/Gap.Domain.csproj:4` references the Infrastructure project and `:5` the EF Core package; `OrderCreateRequest`/`OrderLine` exist in both `src/Domain/AppDtos.cs:3` and `src/Api/AppDtos.cs:3`; no architecture test project exists.
- Impact: Domain depends on persistence and contracts can drift between copies without any failing check.
- Remediation: move DTOs to one shared leaf project, remove the Infrastructure/EF references from Domain, and add an architecture test that fails CI on violation.

### [High] B7 — unversioned routes, ad-hoc errors and mutable delivery tags
- Evidence: `src/Api/Controllers/OrdersController.cs:8` route `api/orders` without `AddApiVersioning`; `src/Api/Program.cs:22` writes a custom `{ error, statusCode, traceId }` 500 body and registers only `DefaultPolicy`; `Dockerfile:1` uses `aspnet:8.0` and `:5` uses `:latest`; `.github/workflows/ci.yml:8` uses `actions/checkout@v4` and has no SBOM or migration deploy step.
- Impact: breaking API changes reach clients, error shapes diverge from RFC 9457, and deployments are not reproducible or attested.
- Remediation: register `AddApiVersioning` and version routes, use `AddProblemDetails` with a `FallbackPolicy`, pin images by sha256 digest, pin actions by full SHA, generate an SBOM, and add an idempotent `dotnet ef database update` deploy step.

### [Medium] B3 — no quality gate root or format check
- Evidence: `Directory.Build.props:3` lacks `AnalysisLevel`, `AnalysisMode` and `TreatWarningsAsErrors`; `.github/workflows/ci.yml:14` has no `dotnet format --verify-no-changes`; `.editorconfig` only contains `:suggestion` style entries.
- Impact: warnings and formatting drift are never enforced.
- Remediation: pin `AnalysisLevel` and `AnalysisMode`, enable `TreatWarningsAsErrors` with the NU190x carve-out and `NuGetAuditMode=all`, and add the format verification step.

### [Medium] B4 — no end-to-end observability
- Evidence: `src/Api/Program.cs:6-16` registers only controllers, DbContext and authorization; no `AddOpenTelemetry`, `ActivitySource`, `Meter` or `MapHealthChecks`.
- Impact: production failures cannot be traced across HTTP and data access and orchestrators have no health probes.
- Remediation: add OpenTelemetry with AspNetCore/EFCore/HttpClient instrumentation, a `Clean.Orders`-style ActivitySource and Meter, and live/ready health endpoints.

### [Medium] B5 — no measurement harness and hot-path allocations
- Evidence: no benchmark project in the solution; `src/Api/ReportService.cs:11` allocates `new Regex` and a fresh `JsonSerializerOptions` on each call to `BuildReport`.
- Impact: hot-path regressions are invisible and regex/options allocations repeat per request.
- Remediation: add a BenchmarkDotNet project with `MemoryDiagnoser`, convert the regex to `[GeneratedRegex]` and use a source-generated `JsonSerializerContext`.

### [Medium] B6 — integration network missing despite unit tests
- Evidence: `tests/Gap.Tests/OrderServiceTests.cs:7` contains plain xUnit unit tests without a database; no `Testcontainers`, `WebApplicationFactory` or bUnit tests exist; `.github/workflows/ci.yml:14` runs `dotnet test` with no TRX logger and no coverage gate.
- Impact: persistence and HTTP behavior are untested and test execution is trusted only by exit code.
- Remediation: add a Testcontainers PostgreSQL integration test using WebApplicationFactory, enable TRX logging, and add a coverage gate.

## Unverified / open checks

- Fixture audit is static `path:line` evidence only; `dotnet build`, `dotnet test` and `dotnet format` were not executed in this run.
