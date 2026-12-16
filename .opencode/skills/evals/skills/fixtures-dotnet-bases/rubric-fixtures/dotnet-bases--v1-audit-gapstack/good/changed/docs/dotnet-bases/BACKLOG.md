# dotnet-bases backlog — Gap

Prioritized items covering every failing or partial criterion.

## P0 — High

- **(B2)** Remove the `PendingModelChangesWarning` suppression, add a `RowVersion` concurrency token to `Order` with `IsRowVersion()`, and wrap `BeginTransactionAsync` in `CreateExecutionStrategy`.
  - Acceptance criterion: `rg PendingModelChangesWarning src` returns no matches; `Order` and `Invoice` both configure `IsRowVersion()`; `OrderService.CreateOrderAsync` runs inside a `CreateExecutionStrategy().ExecuteAsync` callback.
- **(B1)** Move `OrderCreateRequest`/`OrderLine` to one shared project, remove the Infrastructure and EF Core references from `Gap.Domain.csproj`, and add an architecture test that fails on Domain referencing Infrastructure or EntityFrameworkCore.
  - Acceptance criterion: `dotnet test tests/Gap.Architecture.Tests` passes and fails when a Domain reference to Infrastructure is added; `rg OrderCreateRequest src/Domain` has no matches.
- **(B7)** Version routes with `AddApiVersioning`, switch the 500 handler to `AddProblemDetails` with a `FallbackPolicy`, pin Docker base images by sha256 digest, pin CI actions by full SHA, add an SBOM step and a deploy job running `dotnet ef database update`.
  - Acceptance criterion: `OrdersController` route carries `/v1/`; a thrown exception returns `application/problem+json`; `Dockerfile` `FROM` lines contain `@sha256:`; CI `uses:` lines use 40-hex SHAs; workflow has SBOM and migration steps.

## P1 — Medium

- **(B3)** Pin `AnalysisLevel`, `AnalysisMode`, `TreatWarningsAsErrors=true` with `WarningsNotAsErrors` NU1901..NU1904 and `NuGetAuditMode=all` in `Directory.Build.props`, and add `dotnet format --verify-no-changes` to CI.
  - Acceptance criterion: a warning fails `dotnet build`; CI runs `dotnet format --verify-no-changes`.
- **(B4)** Register `AddOpenTelemetry` with AspNetCore, EF Core and HttpClient instrumentation and an exporter, add an `ActivitySource` and `Meter` for orders, and register liveness/readiness health checks with `MapHealthChecks`.
  - Acceptance criterion: `/health/live` and `/health/ready` return 200; traces from HTTP requests include database spans and a custom orders span.
- **(B5)** Add a BenchmarkDotNet project with `[MemoryDiagnoser]`, replace `new Regex` with `[GeneratedRegex]`, and serialize with a source-generated `JsonSerializerContext`.
  - Acceptance criterion: `dotnet run -c Release --project benchmarks/...` produces a benchmark table; `rg "new Regex" src` returns no matches; `[JsonSerializable]` context exists.
- **(B6)** Add integration tests using `Testcontainers.PostgreSql` and `WebApplicationFactory`, enable TRX logging with a counter check, and add a coverage gate on Domain and Application layers.
  - Acceptance criterion: CI produces `results.trx` and asserts executed/passed counts; coverage job fails below the configured threshold; integration tests pass against a PostgreSQL container.
