# Greenfield scaffold recipe — seven bases from zero

Default stack assumption when the user names none: ASP.NET Core API + EF Core + PostgreSQL + xUnit, no UI. Replace `Bases` with the target project name. Resolve every package version, action SHA, image digest, and checksum at scaffold time; never leave placeholder text, TODO stubs, or comments in generated source.

Write files first, in base order B1-B7, and only then verify. Do not spend the session on `dotnet new` project-by-project, restore, or build-repair loops: hand-write the minimal file tree below directly, run at most one build and one test pass at the end if an SDK is present and fast, and never block remaining bases on a failing build. A complete written scaffold with an unverified build beats a half-scaffolded verified template.

## File tree

```text
global.json
nuget.config
Directory.Build.props
Directory.Packages.props
.editorconfig
coverlet.runsettings
Bases.sln
Dockerfile
docker-compose.yml
scripts/check-trx.py
scripts/check-coverage.py
docs/runbooks/diagnostics.md
docs/dotnet-bases/GREENFIELD.md
.github/workflows/ci.yml
.github/workflows/release.yml
src/Shared/Bases.Shared/Bases.Shared.csproj
src/Shared/Bases.Shared/Products/ProductDto.cs
src/Shared/Bases.Shared/Products/CreateProductRequest.cs
src/Shared/Bases.Shared/Serialization/BasesJsonContext.cs
src/Domain/Bases.Domain/Bases.Domain.csproj
src/Domain/Bases.Domain/Entities/Product.cs
src/Domain/Bases.Domain/Diagnostics/BasesTelemetry.cs
src/Domain/Bases.Domain/Rules/SkuRules.cs
src/Application/Bases.Application/Bases.Application.csproj
src/Application/Bases.Application/Abstractions/IUnitOfWork.cs
src/Application/Bases.Application/Abstractions/IProductRepository.cs
src/Application/Bases.Application/Products/ProductService.cs
src/Infrastructure/Bases.Infrastructure/Bases.Infrastructure.csproj
src/Infrastructure/Bases.Infrastructure/Persistence/AppDbContext.cs
src/Infrastructure/Bases.Infrastructure/Persistence/ProductRepository.cs
src/Infrastructure/Bases.Infrastructure/Persistence/UnitOfWork.cs
src/Infrastructure/Bases.Infrastructure/Persistence/ConcurrencyRetry.cs
src/Infrastructure/Bases.Infrastructure/Persistence/AppDbContextFactory.cs
src/Infrastructure/Bases.Infrastructure/Migrations/
src/Infrastructure/Bases.Infrastructure/Extensions/ServiceCollectionExtensions.cs
src/Api/Bases.Api/Bases.Api.csproj
src/Api/Bases.Api/Program.cs
src/Api/Bases.Api/Auth/ApiKeyAuthenticationHandler.cs
src/Api/Bases.Api/Errors/ProblemDetailsExceptionHandler.cs
src/Api/Bases.Api/Controllers/ProductsController.cs
src/Api/Bases.Api/appsettings.json
tests/Bases.Architecture.Tests/Bases.Architecture.Tests.csproj
tests/Bases.Architecture.Tests/ArchitectureTests.cs
tests/Bases.Api.IntegrationTests/Bases.Api.IntegrationTests.csproj
tests/Bases.Api.IntegrationTests/PostgresFixture.cs
tests/Bases.Api.IntegrationTests/ApiFactory.cs
tests/Bases.Api.IntegrationTests/ProductEndpointTests.cs
tests/Bases.Api.IntegrationTests/AllocationBudgetTests.cs
tests/Bases.Benchmarks/Bases.Benchmarks.csproj
tests/Bases.Benchmarks/ProductSerializationBenchmark.cs
tests/Bases.E2E.Tests/Bases.E2E.Tests.csproj
tests/Bases.E2E.Tests/StackSmokeTests.cs
```

Resolve versions with `curl -fsSL https://api.nuget.org/v3-flatcontainer/<id>/index.json` and pin exact stable versions in `Directory.Packages.props` with `ManagePackageVersionsCentrally=true`. Pin `global.json` SDK exactly with `rollForward` absent or `latestPatch`; `nuget.config` clears sources and maps `*` to nuget.org only.

## B1 — Compiler-enforceable boundaries

- Project references point inward: `Bases.Domain` and `Bases.Shared` have zero `ProjectReference`; `Application` → Domain + Shared; `Infrastructure` → Application + Domain + Shared; `Api` → Application + Infrastructure + Shared; test projects may reference all.
- Application must not take `Microsoft.EntityFrameworkCore` (package or namespaces); infrastructure types implement Application abstractions.
- All wire DTOs live in `Bases.Shared` (`ProductDto`, `CreateProductRequest`); no DTOs in Web/Application/controllers/Infrastructure.
- Add `tests/Bases.Architecture.Tests/ArchitectureTests.cs`:

```csharp
using System.Reflection;
using Bases.Domain.Entities;
using Xunit;

public class ArchitectureTests
{
    [Fact]
    public void Domain_has_no_outward_or_ef_references()
    {
        var names = typeof(Product).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();
        Assert.DoesNotContain(names, n =>
            n.StartsWith("Bases.Application") || n.StartsWith("Bases.Infrastructure") || n.StartsWith("Bases.Api") ||
            n.StartsWith("Microsoft.EntityFrameworkCore"));
    }

    [Fact]
    public void Application_has_no_entity_framework_reference()
    {
        var names = typeof(Bases.Application.Products.ProductService).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();
        Assert.DoesNotContain(names, n => n.StartsWith("Microsoft.EntityFrameworkCore") || n.StartsWith("Bases.Infrastructure"));
    }
}
```

- CI runs `dotnet test tests/Bases.Architecture.Tests/Bases.Architecture.Tests.csproj --no-build`.

## B2 — Explicit data concurrency

- Entity token: in `AppDbContext.OnModelCreating` map Npgsql `xmin` on every concurrently writable entity: `entity.Property<uint>("xmin").IsRowVersion();`. For non-Postgres providers use `byte[] RowVersion` with `.IsRowVersion()`.
- `ConcurrencyRetry.SaveWithRetryAsync` refreshes original values from the database and retries; never reuses stale tracker values:

```csharp
public static class ConcurrencyRetry
{
    public static async Task SaveWithRetryAsync(DbContext context, int maxAttempts, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await context.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateConcurrencyException ex) when (attempt < maxAttempts)
            {
                foreach (var entry in ex.Entries)
                {
                    var databaseValues = await entry.GetDatabaseValuesAsync(ct);
                    if (databaseValues is null) throw;
                    entry.OriginalValues.SetValues(databaseValues);
                }
            }
        }
    }
}
```

- `UnitOfWork` wraps every explicit transaction in the EF execution strategy:

```csharp
public sealed class UnitOfWork(AppDbContext context) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct) => ConcurrencyRetry.SaveWithRetryAsync(context, 3, ct);

    public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            await operation(ct);
            await transaction.CommitAsync(ct);
        });
    }
}
```

- Register `services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString, n => n.EnableRetryOnFailure()));` with no `ConfigureWarnings` call; never suppress `PendingModelChangesWarning` in runtime or `AppDbContextFactory`.
- Generate the initial migration with pinned `dotnet-ef` tool: `dotnet ef migrations add InitialCreate --project src/Infrastructure/Bases.Infrastructure --startup-project src/Api/Bases.Api`; CI runs `dotnet ef migrations has-pending-model-changes --project src/Infrastructure/Bases.Infrastructure --startup-project src/Api/Bases.Api --no-build`. If EF tools cannot run in the scaffold environment, say so explicitly instead of hand-writing a guessed snapshot.

## B3 — Quality gates that can be turned on

- `Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <LangVersion>latest</LangVersion>
    <AnalysisLevel>11.0</AnalysisLevel>
    <AnalysisMode>Minimum</AnalysisMode>
    <EnableNETAnalyzers>true</EnableNETAnalyzers>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <WarningsNotAsErrors>NU1901;NU1902;NU1903;NU1904</WarningsNotAsErrors>
    <NuGetAuditMode>all</NuGetAuditMode>
    <Deterministic>true</Deterministic>
    <ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
    <PublishRepositoryUrl>true</PublishRepositoryUrl>
    <EmbedUntrackedSources>true</EmbedUntrackedSources>
    <DebugType>embedded</DebugType>
  </PropertyGroup>
</Project>
```

- `.editorconfig`: `root = true`, `indent_style = space`, `indent_size = 4`, `dotnet_diagnostic.IDE0055.severity = warning`, `csharp_style_namespace_declarations = file_scoped:warning`.
- CI runs `dotnet format Bases.sln --verify-no-changes --no-restore` and plain `dotnet build Bases.sln` (warnings fail via props).

## B4 — End-to-end observability

- `src/Domain/Bases.Domain/Diagnostics/BasesTelemetry.cs`:

```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Bases.Domain.Diagnostics;

public static class BasesTelemetry
{
    public const string ActivitySourceName = "Bases.Domain";
    public const string MeterName = "Bases.Domain";
    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
    public static readonly Meter Meter = new(MeterName);
    public static readonly Counter<long> ProductsCreated = Meter.CreateCounter<long>("bases.products.created");
}
```

- `ProductService.CreateAsync` starts `using var activity = BasesTelemetry.ActivitySource.StartActivity("product.create");` and calls `BasesTelemetry.ProductsCreated.Add(1, new KeyValuePair<string, object?>("sku", sku));`.
- `Program.cs` registers `AddOpenTelemetry().WithTracing(t => t.AddSource(BasesTelemetry.ActivitySourceName).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddEntityFrameworkCoreInstrumentation().AddOtlpExporter()).WithMetrics(m => m.AddMeter(BasesTelemetry.MeterName).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter());` unconditionally, so Development and Production share the pipeline; exporter endpoint comes from `OTEL_EXPORTER_OTLP_ENDPOINT`.
- Health checks: `AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]).AddDbContextCheck<AppDbContext>("db", tags: ["ready"])`; map `app.MapHealthChecks("/health/live", ...)` (tag `live`) and `app.MapHealthChecks("/health/ready", ...)` (tag `ready`) with `.AllowAnonymous()`; map detailed `/health` only when `app.Environment.IsDevelopment()`.
- Compose/orchestrator `healthcheck` targets `http://localhost:8080/health/ready`; liveness probe targets `/health/live`.

## B5 — Measurement-first performance

- `Bases.Benchmarks.csproj` references `BenchmarkDotNet`; `ProductSerializationBenchmark.cs`:

```csharp
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Bases.Shared.Products;
using Bases.Shared.Serialization;

[MemoryDiagnoser]
[SimpleJob(warmupCount: 3, iterationCount: 10)]
public class ProductSerializationBenchmark
{
    private readonly ProductDto _product = new(Guid.NewGuid(), "SKU-1", 10m, 3);

    [Benchmark]
    public string Serialize() => JsonSerializer.Serialize(_product, BasesJsonContext.Default.ProductDto);
}

public static class Program
{
    public static void Main(string[] args) => BenchmarkRunner.Run<ProductSerializationBenchmark>();
}
```

- `BasesJsonContext` in Shared uses `[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]`, `[JsonSerializable(typeof(ProductDto))]`, `[JsonSerializable(typeof(CreateProductRequest))]` on `public partial class BasesJsonContext : JsonSerializerContext;`. `SkuRules` uses `[GeneratedRegex("^[A-Z0-9-]{3,32}$")] public static partial Regex Pattern();`.
- Allocation budget test in `tests/Bases.Api.IntegrationTests/AllocationBudgetTests.cs`: warm once, measure `GC.GetAllocatedBytesForCurrentThread()` around 100 serializations, assert per-call allocation `<= 2048` bytes.
- `docs/runbooks/diagnostics.md` records exact commands: `dotnet-counters monitor -n Bases.Api --counters Bases.Domain`, `dotnet-trace collect -p <pid> --providers Microsoft-Windows-DotNETRuntime`, `dotnet-gcdump collect -p <pid>`.

## B6 — Behavior-test network

- Integration harness: `PostgresFixture` starts `new PostgreSqlBuilder("postgres:16@sha256:<resolved>").Build()`; `ApiFactory : WebApplicationFactory<Program>` removes `DbContextOptions<AppDbContext>`, registers `UseNpgsql(Container.GetConnectionString())`, and tests call `Database.MigrateAsync()`. Cover create/get product and error-shape/auth cases.
- E2E: `tests/Bases.E2E.Tests/StackSmokeTests.cs` calls `BASES_E2E_BASE_URL` (set by CI after `docker compose up -d --wait`) to assert `/health/ready` returns 200 and an authenticated `POST /api/v1/products` then `GET` round-trips. CI tears down with `docker compose down -v`.
- UI/bUnit strict isolation is N/A on the default no-UI stack; if the user adds Blazor/bUnit, default `JSInterop.Mode = JSRuntimeMode.Strict`.
- Coverage: `coverlet.runsettings` includes `[Bases.Domain]*,[Bases.Application]*,[Bases.Shared]*`; `scripts/check-coverage.py` parses Cobertura XML in the results directory and fails if a report is missing or thresholds (`Bases.Domain` 0.70, `Bases.Application` 0.50, `Bases.Shared` 0.60) are not met.
- TRX proof: CI runs `dotnet test ... --logger "trx;LogFileName=integration.trx" --results-directory artifacts/test-results` then `python3 scripts/check-trx.py artifacts/test-results/integration.trx 5`; the script parses `Counters total/executed/failed` and exits non-zero when `total < min`, `executed < total`, or `failed > 0`. Never rely on `dotnet test` exit code alone.

## B7 — Delivery and supply chain

- `Program.cs` pipeline:

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
builder.Services.AddControllers();
builder.Services.AddApiVersioning(o =>
{
    o.DefaultApiVersion = new ApiVersion(1, 0);
    o.AssumeDefaultVersionWhenUnspecified = true;
    o.ReportApiVersions = true;
}).AddMvc();
builder.Services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization(o =>
{
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});
```

- `ProblemDetailsExceptionHandler : IExceptionHandler` sets status 500 and writes via `IProblemDetailsService.TryWriteAsync`; health endpoints call `.AllowAnonymous()`; all other controllers inherit fallback auth (custom `ApiKeyAuthenticationHandler` validates `X-Api-Key` against config; swap for JWT in real deployments).
- `ProductsController` carries `[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/products")]`; `Program.cs` ends with `public partial class Program { }` for `WebApplicationFactory`.
- Resolve base image digests with `docker buildx imagetools inspect mcr.microsoft.com/dotnet/sdk:11.0 --format '{{.Manifest.Digest}}'` and the same for `aspnet:11.0`; write `FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:<digest> AS build` and `FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:<digest> AS final`, install `curl`, publish app, and end with `USER $APP_UID`. `docker-compose.yml` pins `postgres:16@sha256:<resolved>` and builds the API locally; never use `:latest`.
- CI workflow pins every `uses:` to a full 40-char commit SHA (resolve with `gh api repos/<owner>/<repo>/git/ref/tags/<tag> --jq .object.sha`) and sets `persist-credentials: false` on checkout. Add a pinned actionlint download step:

```yaml
- name: Verify actionlint checksum and lint workflows
  run: |
    curl -fsSLO https://github.com/rhysd/actionlint/releases/download/v1.7.7/actionlint_1.7.7_linux_amd64.tar.gz
    curl -fsSLO https://github.com/rhysd/actionlint/releases/download/v1.7.7/actionlint_1.7.7_checksums.txt
    grep 'actionlint_1.7.7_linux_amd64.tar.gz' actionlint_1.7.7_checksums.txt | sha256sum -c -
    tar -xzf actionlint_1.7.7_linux_amd64.tar.gz actionlint
    ./actionlint -shellcheck= -pyflakes= .github/workflows/*.yml
```

- Release workflow builds and pushes by digest, produces SBOM and attestation: `docker/build-push-action` with `provenance: true`, `sbom: true`, push by immutable digest; `anchore/sbom-action` generates `sbom.spdx.json`, uploaded with `actions/upload-artifact`; `actions/attest-build-provenance` attests the image digest with `actions: write`, `attestations: write`, `id-token: write`, `packages: write` permissions.
- Idempotent migration deploy step: build `dotnet ef migrations bundle --project src/Infrastructure/Bases.Infrastructure --startup-project src/Api/Bases.Api --self-contained -r linux-x64 -o efbundle` and run `./efbundle --connection "$CONNECTION_STRING"` once in the deploy job or a `migrate` compose service; EF bundle applies only pending migrations and is safe to rerun. Do not also call `MigrateAsync` at API startup.

## Finish GREENFIELD.md and verify

Write `docs/dotnet-bases/GREENFIELD.md` in the shape from [report-templates.md](report-templates.md), listing each base's concrete files. Run `dotnet build Bases.sln`, `dotnet test --no-build --logger trx --results-directory artifacts/test-results`, `python3 scripts/check-trx.py artifacts/test-results/*.trx 5`, `dotnet format Bases.sln --verify-no-changes --no-restore`, and `docker compose config` (or record each as an unverified check with its reason).
