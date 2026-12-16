# .NET bases audit — ArggonStores

## Verdict table

| Base | Verdict | Primary evidence |
|---|---|---|
| B1 | PARTIAL | `src/api/ArggonStores.Application/ArggonStores.Application.csproj:10` — `<PackageReference Include="Microsoft.EntityFrameworkCore" />` and `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:6` — `using Microsoft.EntityFrameworkCore;` violate Domain-only Application; `src/api/ArggonStores.Application/Stores/StoreDtos.cs:3` and `src/blazor/ArggonStores.Web/Models/Common.cs:101` hold wire DTOs outside `ArggonStores.Shared`; `tests/ArggonStores.Api.Tests/Build/ArchitectureProjectTests.cs:19` runs in `.github/workflows/ci.yml:82` |
| B2 | FAIL | `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:1360` — `entity.Property<uint>("xmin").IsRowVersion();` exists for CashShift and `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:1167` — `.IsRowVersion()` for StoreInventory, but Product (`:142`) and EcommerceOrder (`:750`) lack tokens while written from multiple paths (`src/api/ArggonStores.Application/Products/ProductService.cs:342`, `src/api/ArggonStores.Application/PlatformAdmin/PlatformCatalogService.cs:99`); `PendingModelChangesWarning` is ignored at `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:72`; transactions sit outside execution strategy at `src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs:101` |
| B3 | FAIL | `Directory.Build.props:1-9` has no `TreatWarningsAsErrors`/`AnalysisLevel`/`AnalysisMode`; only `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:8` sets per-project `<WarningsAsErrors>$(WarningsAsErrors);CS8509</WarningsAsErrors>`; `dotnet format ArggonStores.slnx --verify-no-changes --no-restore` exists at `.github/workflows/ci.yml:72` |
| B4 | PARTIAL | `aspire/ArggonStores.ServiceDefaults/Extensions.cs:31` — `builder.Services.AddOpenTelemetry()` with `.WithTracing` (`:43`) `AddAspNetCoreInstrumentation()` (`:45`), `AddHttpClientInstrumentation()` (`:46`), `AddEntityFrameworkCoreInstrumentation()` (`:47`), `AddOtlpExporter()` (`:48`); health endpoints `src/api/ArggonStores.Api/Program.cs:779` and `:785` wired by `aspire/ArggonStores.AppHost/Program.cs:177`; no `ActivitySource` found in `src`/`aspire` |
| B5 | FAIL | `ArggonStores.slnx:1-13` lists no benchmark project and `Directory.Packages.props:7-61` has no `BenchmarkDotNet`; no `MemoryDiagnoser`, allocation budget, diagnostics routine, or `JsonSerializerContext` in the tree; `[GeneratedRegex]` exists at `scripts/ArggonStores.DbScripts/SchemaMigrations.cs:272` |
| B6 | PARTIAL | `tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainer.cs:26` — `new PostgreSqlBuilder("postgres:16")` and `tests/ArggonStores.Api.Tests/Common/IntegrationTestFactory.cs:21` — `WebApplicationFactory<Program>`; E2E at `tests/ArggonStores.E2E.Tests/E2EAppHostFixture.cs:32` — `DistributedApplicationTestingBuilder`; coverage gate at `.github/workflows/ci.yml:118-121`; bUnit defaults to `JSRuntimeMode.Loose` at `tests/ArggonStores.Web.Tests/Common/StorefrontTestServices.cs:19`; TRX guard not wired into CI |
| B7 | FAIL | `src/api/ArggonStores.Api/Program.cs:453` — `options.DefaultPolicy = ...` with no `FallbackPolicy`; `src/api/ArggonStores.Api/Program.cs:733` — `UseExceptionHandler` writes custom `{error,statusCode,traceId}` JSON (`:748`); `docker-compose.yml:29` — `image: ${API_IMAGE:-ghcr.io/arggon/arggonstores-api:latest}` and Dockerfiles use tag-only `FROM`; `src/api/ArggonStores.Api/Controllers/FederationController.cs:16` — `[Route("api/federation")]` unversioned; `.github/workflows/release.yml:70` — `sbom: true` (met) |

## Findings

### B7-01 No FallbackPolicy leaves metadata-less endpoints fail-open — Severity: Critical
- Evidence: `src/api/ArggonStores.Api/Program.cs:443` — `builder.Services.AddAuthorization(options =>` sets only `options.DefaultPolicy` at `:453`; `rg -n 'FallbackPolicy' src aspire tests .github` returns zero matches; public routes are explicit `[AllowAnonymous]` (for example `src/api/ArggonStores.Api/Controllers/PublicController.cs:19`).
- Impact: any new endpoint without `[Authorize]`/policy metadata is reachable anonymously; authorization fails open instead of closed.
- Remediation: set `options.FallbackPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build()` in `Program.cs` and keep every public endpoint explicitly `[AllowAnonymous]`; add a test that a metadata-less endpoint returns 401.

### B2-01 Multi-writer entities lack concurrency tokens — Severity: High
- Evidence: `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:142` — `modelBuilder.Entity<Product>(entity =>` has no `IsRowVersion`/`IsConcurrencyToken`; Product is written from `src/api/ArggonStores.Application/Products/ProductService.cs:342` and `src/api/ArggonStores.Application/PlatformAdmin/PlatformCatalogService.cs:99`; `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:750` — `modelBuilder.Entity<EcommerceOrder>(entity =>` has no token while written from `src/api/ArggonStores.Application/Orders/OrderService.cs:508` and `src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs:20`. Compliant controls exist: `PosDbContext.cs:1360` — `entity.Property<uint>("xmin").IsRowVersion();` (CashShift), `PosDbContext.cs:1167-1168` — `.IsRowVersion()` / `.IsConcurrencyToken();` (StoreInventory), `PosDbContext.cs:707-708` (EcommerceCart), `PosDbContext.cs:1220-1221` (StoreSettings), `src/api/ArggonStores.Infrastructure/Data/Configurations/Billing/StoreSubscriptionConfiguration.cs:24` — `entity.Property<uint>("xmin").IsRowVersion();`.
- Impact: concurrent edits from two paths can overwrite each other (lost updates) on Product and EcommerceOrder; the load-bearing concurrency criterion is not met across all multi-writer entities.
- Remediation: configure `entity.Property<uint>("xmin").IsRowVersion();` (or equivalent) for every multi-writer entity (Product, EcommerceOrder, Store, StoreProduct, StoreProductPrice, StoreCustomer, WebhookEvent where not already guarded by atomic conditional writes), generate a migration, and cover conflicts with tests.

### B2-03 Explicit transactions run outside the execution strategy — Severity: High
- Evidence: `src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs:101` (also `:158`, `:294`, `:491`, `:512`) and `src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs:264` call `BeginTransactionAsync` outside `CreateExecutionStrategy()`; retries are enabled at `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:69` — `npgsqlOptions.EnableRetryOnFailure(maxRetryCount, TimeSpan.FromSeconds(maxRetryDelay), null);`. Compliant controls: `src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs:23-26` and `src/api/ArggonStores.Infrastructure/Repositories/WebhookEventRepository.cs:151-153` wrap transactions in the strategy.
- Impact: with retry enabled, manual transactions outside the execution strategy can throw `InvalidOperationException` or fail to retry after transient failures.
- Remediation: wrap each manual transaction in `_db.Database.CreateExecutionStrategy().ExecuteAsync(async () => { await using var tx = ...; ... })` as `UnitOfWork` does.

### B2-04 PendingModelChangesWarning is suppressed at runtime and design time — Severity: High
- Evidence: `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:72` — `dbOptions.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));` and `src/api/ArggonStores.Infrastructure/Data/PosDbContextFactory.cs:40` — `.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))`; no pending-model check in `tests`, `scripts`, or `.github`.
- Impact: model/schema drift is silent instead of failing loudly, risking runtime query/schema corruption.
- Remediation: remove both `Ignore` calls; add a CI pending-model check (or snapshot-asserting test) so drift fails.

### B3-01 No root TreatWarningsAsErrors, NU190x carve-out, or NuGetAudit — Severity: High
- Evidence: `Directory.Build.props:1-9` defines only `TargetFramework`, `Nullable`, `ImplicitUsings`, `LangVersion`, and `AllowMissingPrunePackageData`; the only warning gate is per-project `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:8` — `<WarningsAsErrors>$(WarningsAsErrors);CS8509</WarningsAsErrors>`; no `TreatWarningsAsErrors`, `WarningsNotAsErrors`, `NuGetAudit`, or `NuGetAuditMode` exists at the root.
- Impact: warnings remain non-fatal and audit/security warnings can be ignored; the load-bearing quality gate is missing.
- Remediation: add root `TreatWarningsAsErrors=true`, `WarningsNotAsErrors=NU1901;NU1902;NU1903;NU1904`, `NuGetAudit=true`, `NuGetAuditMode=all`; burn down existing warnings and record the baseline count in the PR.

### B5-01 No BenchmarkDotNet harness with MemoryDiagnoser — Severity: High
- Evidence: `ArggonStores.slnx:1-13` lists twelve projects with no benchmark project; `Directory.Packages.props:7-61` has no `BenchmarkDotNet` package version; `rg -n 'BenchmarkDotNet|MemoryDiagnoser|\[Benchmark\]' . --glob '!evals/**' --glob '!docs/**'` returns zero matches.
- Impact: there is no measurement-first performance harness for hot paths; the load-bearing benchmark criterion is absent.
- Remediation: add a BenchmarkDotNet project referencing the centrally managed package, annotate with `[MemoryDiagnoser]`, and benchmark a real hot path (checkout pricing, cart/order creation, or critical DTO serialization).

### B7-02 Container images are tag-pinned, including mutable latest defaults — Severity: High
- Evidence: `src/api/ArggonStores.Api/Dockerfile:1` — `FROM mcr.microsoft.com/dotnet/sdk:11.0`, `:22` — `FROM busybox:musl`, `:27` — `FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra`; `src/blazor/ArggonStores.Web/Dockerfile:1` — `FROM node:26-alpine`, `:8` — `FROM mcr.microsoft.com/dotnet/sdk:11.0`, `:26` — `FROM nginx:1.31-alpine`; `scripts/ArggonStores.DbScripts/Dockerfile:1` and `:22`; `compose/production/backup.Dockerfile:1` — `FROM postgres:16-bookworm`; `docker-compose.yml:29` and `:75` default to `ghcr.io/arggon/arggonstores-*:latest`; `rg -n '@sha256:' src compose docker-compose.yml scripts/ArggonStores.DbScripts` returns zero matches.
- Impact: mutable tags can change the executed image between builds/deploys; the load-bearing delivery integrity criterion fails.
- Remediation: pin every `FROM` and deployed image reference by full `@sha256:<64 hex>` digest and remove `:latest` defaults from compose.

### B7-05 Downloaded Aspire CLI is executed without checksum verification — Severity: High
- Evidence: `.github/workflows/ci.yml:217` — `curl -sSL https://aspire.dev/install.sh | bash -s -- --version 17.0.1 --skip-path -i "$HOME/.aspire/bin"` and `.github/workflows/ci-local.yml:135` — same unverified download; actions themselves are SHA-pinned (compliant context, for example `.github/workflows/ci.yml:31` — `actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1`).
- Impact: a compromised installer or MITM changes CI execution without detection; the supply-chain checksum criterion fails.
- Remediation: download the installer or tool to a file, verify a pinned `sha256sum -c` before executing, or replace the `curl | bash` with a SHA-pinned action/package.

### B1-01 Application layer depends on EF Core and its exception types — Severity: High
- Evidence: `src/api/ArggonStores.Application/ArggonStores.Application.csproj:10` — `<PackageReference Include="Microsoft.EntityFrameworkCore" />`; `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:6` — `using Microsoft.EntityFrameworkCore;` and `:107` — `catch (DbUpdateConcurrencyException)`. Domain is clean (`src/api/ArggonStores.Domain/ArggonStores.Domain.csproj:1-13` has no references) and `src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs:23` wraps transactions, but the Application boundary is violated; `tests/ArggonStores.Api.Tests/Build/ArchitectureProjectTests.cs:11-17` does not list `Microsoft.EntityFrameworkCore` in `InfraPackageMarkers`.
- Impact: persistence technology leaks into application use cases and the architecture test cannot prevent regression.
- Remediation: move EF-dependent exception handling behind an Application abstraction (or into Infrastructure), remove the EF package from Application, and extend `ArchitectureProjectTests` to forbid EF packages/types in Application.

### B2-02 Concurrency conflicts are not resolved from database values — Severity: Medium
- Evidence: `rg -n 'GetDatabaseValues|OriginalValues|SetValues\(' src --glob '*.cs'` returns zero matches; `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:107-110` catches `DbUpdateConcurrencyException` and returns a generic conflict, `src/api/ArggonStores.Application/Stores/CashShiftService.cs:147-150` throws a validation error, while `src/api/ArggonStores.Application/Orders/OrderService.cs:107-110` clears the tracker and retries; handlers are divergent.
- Impact: callers receive generic failures instead of refreshed database-derived conflicts, and per-path behavior is inconsistent.
- Remediation: centralize a conflict-resolution helper that refreshes original/current values (`GetDatabaseValuesAsync`/`Reload`/explicit re-read) and retries or returns a database-derived conflict; document any per-path equivalent.

### B1-02 Wire DTOs live outside the shared contracts project — Severity: Medium
- Evidence: `src/api/ArggonStores.Application/Stores/StoreDtos.cs:3` — `public class SelectProductsRequest` is used as `[FromBody]` at `src/api/ArggonStores.Api/Controllers/StoresController.cs:419`; `src/api/ArggonStores.Application/Auth/RefreshRequest.cs:5` — `public class RefreshRequest` is used at `src/api/ArggonStores.Api/Controllers/AuthController.cs:68`; `src/blazor/ArggonStores.Web/Models/Common.cs:101` — `public class StockVersionResponse` is deserialized at `src/blazor/ArggonStores.Web/Services/StockVersionService.cs:38`; the canonical leaf is `src/shared/ArggonStores.Shared/`.
- Impact: API and client contracts drift from the single shared leaf; duplicated request/response shapes are not enforced by the architecture test.
- Remediation: move wire DTOs into `ArggonStores.Shared`, delete duplicates, and add an architecture test rejecting `*Dto`/`*Request`/`*Response` definitions in Application and Web `Models/`.

### B3-02 AnalysisLevel and AnalysisMode are not pinned — Severity: Medium
- Evidence: `Directory.Build.props:1-9` has no `AnalysisLevel`, `AnalysisMode`, `EnableNETAnalyzers`, or `EnforceCodeStyleInBuild`; `.editorconfig:18-33` contains only style `silent`/`suggestion` entries and disables `BL0010`, `BL0012`, `BL0016`.
- Impact: analyzer rules depend on implicit SDK defaults and are not a pinned, reviewable mechanism.
- Remediation: pin `AnalysisLevel` and `AnalysisMode` (or one documented analyzer mechanism) in root props and promote the agreed diagnostics.

### B3-03 Deterministic build and SourceLink properties are absent — Severity: Medium
- Evidence: `Directory.Build.props:1-9` defines no `Deterministic`, `ContinuousIntegrationBuild`, `PublishRepositoryUrl`, `EmbedUntrackedSources`, `DebugType`, or `Microsoft.SourceLink.*` package; `Directory.Packages.props:7-61` has no SourceLink package.
- Impact: builds are not proven reproducible and symbols do not reliably resolve to the commit.
- Remediation: set deterministic/CI build properties, repository URL publication, untracked-sources embedding, one `DebugType` strategy, and SourceLink resolution (SDK-provided on net11 or a current provider package).

### B4-01 No domain ActivitySource spans business operations — Severity: Medium
- Evidence: `rg -n 'ActivitySource|StartActivity' src aspire --glob '*.cs'` returns zero matches; `aspire/ArggonStores.ServiceDefaults/Extensions.cs:43-48` registers only framework instrumentation (`AddAspNetCoreInstrumentation`, `AddHttpClientInstrumentation`, `AddEntityFrameworkCoreInstrumentation`, `AddOtlpExporter`).
- Impact: business operations have no named spans or activity source registered with tracing, so domain-level latency/flow is not observable.
- Remediation: create a named `ActivitySource`, start spans around checkout/order/payment operations, and register it with `.AddSource("<name>")` in the tracing pipeline.

### B5-02 No allocation budgets for critical endpoints — Severity: Medium
- Evidence: `.github/workflows/ci.yml:74-168` runs tests and a coverage gate only; `rg -n 'GetAllocatedBytesForCurrentThread|GetTotalAllocatedBytes' tests` returns zero matches; no benchmark gate or byte budget exists.
- Impact: allocation regressions on critical request paths are not caught.
- Remediation: add an allocation-budget test (or benchmark gate) using `GC.GetAllocatedBytesForCurrentThread` against an explicit byte budget for a critical endpoint/path and run it in CI.

### B5-03 No dotnet-counters / dotnet-trace / dotnet-gcdump routine — Severity: Medium
- Evidence: `rg -n 'dotnet-counters|dotnet-trace|dotnet-gcdump|dotnet-monitor' docs/runbooks scripts .github README.md SELF_HOSTING.md CONTRIBUTING.md` returns zero matches; `.github/workflows/ci.yml:74-168` has no diagnostics step; `docs/runbooks/` contains no diagnostics runbook.
- Impact: incidents have no documented rerunnable way to inspect counters, capture traces, or take gcdumps.
- Remediation: add `docs/runbooks/diagnostics.md` (and optional wrapper script) with exact `dotnet-counters monitor`, `dotnet-trace collect`, and `dotnet-gcdump collect` commands against the API process.

### B5-04 Critical DTO serialization is reflection-based without JsonSerializerContext — Severity: Medium
- Evidence: `src/blazor/ArggonStores.Web/Services/ApiClient.cs:191` — `return JsonSerializer.Deserialize<T>(body, jsonOptions)!;`; `src/api/ArggonStores.Api/Program.cs:89-95` configures MVC JSON without a source-generated `TypeInfoResolver`; `rg -n 'JsonSerializerContext|JsonSerializable' src aspire` returns zero matches; `[GeneratedRegex]` is present at `scripts/ArggonStores.DbScripts/SchemaMigrations.cs:272` (compliant context).
- Impact: hot-path JSON serialization pays reflection costs and is not trim/AOT friendly where source generation is free.
- Remediation: add a source-generated `JsonSerializerContext` for critical Shared DTOs and wire it into API/Web serialization paths.

### B6-01 bUnit JS interop defaults to Loose — Severity: Medium
- Evidence: `tests/ArggonStores.Web.Tests/Common/StorefrontTestServices.cs:19` — `ctx.JSInterop.Mode = JSRuntimeMode.Loose;`; 71 test files use `JSRuntimeMode.Loose` (73 lines) versus 3 files using `JSRuntimeMode.Strict` (14 lines, compliant context `tests/ArggonStores.Web.Tests/Components/UI/ToastTest.cs:282` — `JSInterop.Mode = JSRuntimeMode.Strict;`).
- Impact: missing JS interop registrations are silently tolerated across component tests, hiding broken UI contracts.
- Remediation: default bUnit contexts to `JSRuntimeMode.Strict`, add explicit module/handler registrations where needed, and keep Strict as the default for JS/UI contract tests.

### B6-02 TRX results are written but no TRX counter guard runs in CI — Severity: Medium
- Evidence: `.github/workflows/ci.yml:82-83` writes TRX with `--logger "trx;LogFileName=$RESULTS_DIR/api.trx"` and `web.trx`, but no workflow step invokes `scripts/test-with-trx-guard.sh` (the guard exists at `scripts/test-with-trx-guard.sh:38-91` and is only self-tested in `scripts/ci/run-merge-harnesses.sh:57`); the coverage gate parses Cobertura XML, not TRX counters.
- Impact: a truncated or aborted test run can pass on exit code alone without an explicit executed-count check.
- Remediation: invoke `scripts/test-with-trx-guard.sh` for the API/Web/E2E test steps in CI (or add a TRX counter/expected-count verification step) so incomplete runs fail closed.

### B7-03 External API is unversioned while federation clients depend on it — Severity: Medium
- Evidence: `src/api/ArggonStores.Api/Controllers/FederationController.cs:16` — `[Route("api/federation")]`; external self-hosted federation clients call `/api/federation/*` per `docs/adr/0018-self-hosted-cloud-federation.md:24-26` and `docs/en/api-reference/README.md:189-193`; `rg -n 'AddApiVersioning|ApiVersion\b|ReportApiVersions|MapToApiVersion' src --glob '*.cs'` returns zero matches.
- Impact: contract changes to federation/public endpoints can break deployed self-hosted clients without a version negotiation path.
- Remediation: add API versioning (`AddApiVersioning`, versioned routes, `ReportApiVersions`) before external clients rely further on unversioned routes; document deprecation.

### B7-04 Error responses do not use one RFC 9457 ProblemDetails pipeline — Severity: Medium
- Evidence: `src/api/ArggonStores.Api/Program.cs:733` — `app.UseExceptionHandler(appBuilder =>` writes custom JSON `{ error = "Internal Server Error", statusCode = 500, traceId }` at `:748-752` with `application/json`; `rg -n 'AddProblemDetails' src --glob '*.cs'` returns zero matches; controllers return plain strings such as `src/api/ArggonStores.Api/Controllers/StorefrontController.cs:392` — `return BadRequest("X-Order-Token header is required.");` and build ProblemDetails manually at `src/api/ArggonStores.Api/Controllers/PlatformAdminController.cs:215`.
- Impact: clients receive inconsistent error shapes and content types; unhandled 500s are not ProblemDetails.
- Remediation: register `AddProblemDetails()` with a central exception/status-code pipeline emitting `application/problem+json`, and replace plain error results/duplicated builders with the shared mapper.

## Summary counts

PASS: 0, PARTIAL: 3, FAIL: 4, N/A: 0

## Unverified / open checks

- `dotnet build ArggonStores.slnx` was not run — this is a static audit; warning counts and a burn-down baseline are unmeasured.
- `dotnet test` with `coverlet.runsettings` and Testcontainers was not run — integration/E2E/coverage thresholds were verified statically from configuration and tests.
- `dotnet format ArggonStores.slnx --verify-no-changes --no-restore` was not run — the CI step was verified at `.github/workflows/ci.yml:72`.
- `dotnet ef migrations has-pending-model-changes` / pending-model drift check was not run — suppression was verified statically at `ServiceCollectionExtensions.cs:72` and `PosDbContextFactory.cs:40`; no CI check exists.
- Docker image builds, digest pulls, and `docker compose` smoke runs were not executed — Dockerfiles and compose references were inspected statically.
- Release workflow SBOM/provenance attestations and the deployment migration step were not executed — workflow and script definitions were inspected statically.
- OTLP exporter and `/health/live`/`/health/ready` runtime behavior was not exercised — registrations and wiring were verified statically.
- `scripts/test-with-trx-guard.sh` was not executed — verified statically that it exists and that CI does not invoke it.
