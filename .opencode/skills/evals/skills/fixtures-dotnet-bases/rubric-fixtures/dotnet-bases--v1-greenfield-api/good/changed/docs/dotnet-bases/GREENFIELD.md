# dotnet-bases greenfield — Orders

| Base | Satisfied by |
|---|---|
| B1 | `tests/App.Architecture.Tests/ArchitectureTests.cs` asserts Domain has no Infrastructure or EF references; DTOs in one shared project |
| B2 | `src/Domain/Order.cs` RowVersion; `src/Infrastructure/AppDbContext.cs` IsRowVersion(); `src/Infrastructure/OrderService.cs` CreateExecutionStrategy |
| B3 | `Directory.Build.props` AnalysisLevel, AnalysisMode, TreatWarningsAsErrors, NU190x carve-out, NuGetAuditMode; CI dotnet format --verify-no-changes |
| B4 | `src/Api/Program.cs` AddOpenTelemetry with AspNetCore/EFCore/HttpClient instrumentation, ActivitySource/Meter, MapHealthChecks live and ready |
| B5 | `benchmarks/App.Benchmarks` BenchmarkDotNet with MemoryDiagnoser |
| B6 | `tests/App.Tests/OrdersApiTests.cs` Testcontainers.PostgreSql and WebApplicationFactory; CI TRX logger and coverage gate |
| B7 | `src/Api/Program.cs` AddProblemDetails, AddApiVersioning, FallbackPolicy; `Dockerfile` sha256 digest pins; CI SHA-pinned actions, SBOM and dotnet ef database update |
