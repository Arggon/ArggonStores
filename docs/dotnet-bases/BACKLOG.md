# Backlog — bring ArggonStores to full compliance with the seven bases

## Phase 0 — stop fail-open security, silent drift, and lost updates

### BL-001 (B7) Set a fail-closed authorization FallbackPolicy
- Why: `src/api/ArggonStores.Api/Program.cs:453` sets only `options.DefaultPolicy`; `rg -n 'FallbackPolicy' src aspire tests .github` returns zero matches.
- Remediation: In `Program.cs` `AddAuthorization`, set `options.FallbackPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build()`. Keep every public endpoint explicitly `[AllowAnonymous]`. Add an API test for a metadata-less endpoint asserting 401.
- Acceptance criterion: `rg -n 'FallbackPolicy' src/api/ArggonStores.Api/Program.cs` shows the registration; `dotnet test tests/ArggonStores.Api.Tests --filter FullyQualifiedName~FallbackPolicy` passes a test asserting an endpoint without authorization metadata returns HTTP 401.
- Effort/risk: S / low — inventory all existing `[AllowAnonymous]` routes before enabling to avoid locking out public endpoints.
- Depends on: none.

### BL-002 (B2) Remove PendingModelChangesWarning suppression and add a drift check
- Why: `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:72` and `src/api/ArggonStores.Infrastructure/Data/PosDbContextFactory.cs:40` call `.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))`; no pending-model check exists in `tests`, `scripts`, or `.github`.
- Remediation: Delete both `Ignore` calls. Add a CI step (or snapshot-asserting test) running `dotnet ef migrations has-pending-model-changes --project src/api/ArggonStores.Infrastructure --startup-project src/api/ArggonStores.Api` (or equivalent) so model drift fails.
- Acceptance criterion: `rg -n 'PendingModelChangesWarning' src --glob '*.cs'` returns no matches; the new CI step fails when a model change is introduced without a migration (verify with a temporary un-migrated change, then revert).
- Effort/risk: S / low — runtime/design-time options only; ensure existing migrations match the current model before enabling.
- Depends on: none.

### BL-003 (B2) Wrap every explicit transaction in the execution strategy
- Why: `src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs:101` (also `:158`, `:294`, `:491`, `:512`) and `src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs:264` call `BeginTransactionAsync` outside `CreateExecutionStrategy()` while `ServiceCollectionExtensions.cs:69` enables `EnableRetryOnFailure`. Compliant patterns exist at `src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs:23-26` and `src/api/ArggonStores.Infrastructure/Repositories/WebhookEventRepository.cs:151-153`.
- Remediation: Wrap each manual transaction in `_db.Database.CreateExecutionStrategy().ExecuteAsync(async () => { await using var tx = await ...BeginTransactionAsync(...); ...; await tx.CommitAsync(...); })`, preserving the existing rollback/error mapping inside the delegate.
- Acceptance criterion: `rg -n 'BeginTransactionAsync' src/api` shows each remaining site inside a `CreateExecutionStrategy` delegate (or a shared helper); `dotnet test tests/ArggonStores.Api.Tests` passes the purge and OAuth transaction tests under the retry-enabled provider.
- Effort/risk: S / medium — transaction rollback and Postgres error mapping must remain inside the retried delegate.
- Depends on: none.

### BL-004 (B2) Add concurrency tokens to every multi-writer entity
- Why: `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:142` (Product) and `:750` (EcommerceOrder) have no `IsRowVersion`/`IsConcurrencyToken`; Product is written at `src/api/ArggonStores.Application/Products/ProductService.cs:342` and `src/api/ArggonStores.Application/PlatformAdmin/PlatformCatalogService.cs:99`; EcommerceOrder is written at `src/api/ArggonStores.Application/Orders/OrderService.cs:508` and `src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs:20`. Compliant tokens exist at `PosDbContext.cs:1360` (`entity.Property<uint>("xmin").IsRowVersion();`), `:1167-1168`, `:707-708`, `:1220-1221`, and `src/api/ArggonStores.Infrastructure/Data/Configurations/Billing/StoreSubscriptionConfiguration.cs:24`.
- Remediation: Audit every entity written from more than one path (at least Product, EcommerceOrder, Store, StoreProduct, StoreProductPrice, StoreCustomer, WebhookEvent) and configure `entity.Property<uint>("xmin").IsRowVersion();` (or an explicit atomic conditional write where equivalent). Generate the migration and add conflict tests.
- Acceptance criterion: `rg -n 'IsRowVersion|IsConcurrencyToken' src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs` lists Product and EcommerceOrder alongside the existing tokens; a Testcontainers integration test performs concurrent updates and asserts `DbUpdateConcurrencyException` or a conflict result instead of a silent overwrite.
- Effort/risk: M / medium — new migration and conflict handling; xmin requires Npgsql model configuration.
- Depends on: BL-005 (conflict handling).

### BL-005 (B2) Centralize database-value concurrency conflict resolution
- Why: `rg -n 'GetDatabaseValues|OriginalValues|SetValues\(' src --glob '*.cs'` returns zero matches; `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:107-110` returns a generic conflict, `src/api/ArggonStores.Application/Stores/CashShiftService.cs:147-150` throws, and `src/api/ArggonStores.Application/Orders/OrderService.cs:107-110` retries after `ClearChangeTracker()`.
- Remediation: Add one concurrency-resolution helper that refreshes original/current values from the database (`GetDatabaseValuesAsync`/`Reload`/explicit re-read) and either retries or returns a database-derived conflict; apply it consistently and document any per-path equivalent.
- Acceptance criterion: `rg -n 'GetDatabaseValues|OriginalValues|SetValues\(' src/api` shows the centralized handler; a concurrency integration test asserts the refreshed database values or a database-derived conflict is returned; no handler only logs/throws with stale tracker state.
- Effort/risk: M / medium — touches multiple services; keep domain behavior unchanged.
- Depends on: BL-004 (tokens).

### BL-006 (B7) Pin all container images by full digest
- Why: `src/api/ArggonStores.Api/Dockerfile:1`, `:22`, `:27`, `src/blazor/ArggonStores.Web/Dockerfile:1`, `:8`, `:26`, `scripts/ArggonStores.DbScripts/Dockerfile:1`, `:22`, and `compose/production/backup.Dockerfile:1` use mutable tags; `docker-compose.yml:29` and `:75` default to `ghcr.io/arggon/arggonstores-api:latest` and `ghcr.io/arggon/arggonstores-web:latest`; `rg -n '@sha256:' src compose docker-compose.yml scripts/ArggonStores.DbScripts` returns zero matches.
- Remediation: Resolve each base image and every compose/release image to `@sha256:<64 hex>`; remove `:latest` defaults (require digest refs or validate resolved digests); keep deploy digest resolution in `scripts/deploy/release.sh`.
- Acceptance criterion: `rg -n 'FROM .*@sha256:|image: .*@sha256:' src/api/ArggonStores.Api/Dockerfile src/blazor/ArggonStores.Web/Dockerfile scripts/ArggonStores.DbScripts/Dockerfile compose/production/backup.Dockerfile docker-compose.yml compose/production/docker-compose.yml` shows every base/deployed image digest-pinned; `rg -n ':latest' docker-compose.yml compose/production/docker-compose.yml` returns no matches; `docker buildx build` succeeds for all four images.
- Effort/risk: S / medium — digest pins need renewal when base images receive security updates.
- Depends on: none.

### BL-007 (B7) Checksum-verify downloaded CI tools
- Why: `.github/workflows/ci.yml:217` and `.github/workflows/ci-local.yml:135` execute `curl -sSL https://aspire.dev/install.sh | bash -s -- --version 17.0.1 --skip-path -i "$HOME/.aspire/bin"` with no checksum verification; actions are SHA-pinned (for example `.github/workflows/ci.yml:31`).
- Remediation: Download the pinned installer/archive to a file, verify a recorded `sha256sum -c` before execution (or replace it with a SHA-pinned action/package), and fail closed on mismatch.
- Acceptance criterion: `rg -n 'aspire.dev/install.sh' .github/workflows` shows a preceding `sha256sum -c` verification step (or the unverified `curl | bash` is gone); a workflow harness test asserts the checksum step.
- Effort/risk: S / low — update both CI workflows together.
- Depends on: none.

## Phase 1 — enforce boundaries, quality gates, and test/measurement proof

### BL-008 (B1) Remove EF Core from the Application layer
- Why: `src/api/ArggonStores.Application/ArggonStores.Application.csproj:10` references `Microsoft.EntityFrameworkCore`; `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:6` imports EF and `:107` catches `DbUpdateConcurrencyException`; `src/api/ArggonStores.Domain/ArggonStores.Domain.csproj:1-13` is clean; `tests/ArggonStores.Api.Tests/Build/ArchitectureProjectTests.cs:11-17` does not forbid EF in Application.
- Remediation: Move EF-specific concurrency handling behind an Application port (repository/unit-of-work returns conflict/result) or move that code to Infrastructure; remove the EF package reference from Application; extend `ArchitectureProjectTests.InfraPackageMarkers` to include `Microsoft.EntityFrameworkCore`.
- Acceptance criterion: `rg -n 'EntityFrameworkCore' src/api/ArggonStores.Application` returns no matches; `dotnet test tests/ArggonStores.Api.Tests --filter ArchitectureProjectTests` passes with a new assertion that Application has no EF package/reference.
- Effort/risk: M / medium — requires an abstraction and caller updates.
- Depends on: BL-005.

### BL-009 (B1) Move wire DTOs into ArggonStores.Shared
- Why: `src/api/ArggonStores.Application/Stores/StoreDtos.cs:3` (`SelectProductsRequest`) is used at `src/api/ArggonStores.Api/Controllers/StoresController.cs:419`; `src/api/ArggonStores.Application/Auth/RefreshRequest.cs:5` is used at `src/api/ArggonStores.Api/Controllers/AuthController.cs:68`; `src/blazor/ArggonStores.Web/Models/Common.cs:101` (`StockVersionResponse`) is used at `src/blazor/ArggonStores.Web/Services/StockVersionService.cs:38`.
- Remediation: Move all wire DTOs into `src/shared/ArggonStores.Shared`, delete the duplicates, update references, and add an architecture test rejecting `*Dto`/`*Request`/`*Response` definitions outside the shared leaf.
- Acceptance criterion: `rg -n 'public (sealed )?(class|record) \w+(Dto|Request|Response)\b' src/api/ArggonStores.Application src/blazor/ArggonStores.Web/Models` returns no wire DTOs; controllers and Web services reference `ArggonStores.Shared`; `dotnet build ArggonStores.slnx` succeeds and the new architecture test passes.
- Effort/risk: M / medium — broad mechanical move; do in one wave to avoid duplicate contract types.
- Depends on: none.

### BL-010 (B3) Enable staged TreatWarningsAsErrors with NU190x carve-out
- Why: `Directory.Build.props:1-9` has no `TreatWarningsAsErrors`; only `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:8` sets per-project `<WarningsAsErrors>$(WarningsAsErrors);CS8509</WarningsAsErrors>`; no `WarningsNotAsErrors`, `NuGetAudit`, or `NuGetAuditMode` exists.
- Remediation: Add root `TreatWarningsAsErrors=true`, `WarningsNotAsErrors=NU1901;NU1902;NU1903;NU1904`, `NuGetAudit=true`, `NuGetAuditMode=all`; burn down warnings and record the baseline/current warning count in the PR.
- Acceptance criterion: `rg -n 'TreatWarningsAsErrors|WarningsNotAsErrors|NuGetAuditMode' Directory.Build.props` shows all properties; `dotnet build ArggonStores.slnx` exits 0 with zero warnings (or a recorded staged burn-down count).
- Effort/risk: M / medium — warning burn-down may require small fixes across projects.
- Depends on: BL-011 (pin analyzer mechanism first).

### BL-011 (B3) Pin AnalysisLevel and AnalysisMode
- Why: `Directory.Build.props:1-9` has no `AnalysisLevel`/`AnalysisMode`; `.editorconfig:18-33` contains only style `silent`/`suggestion` entries and disables `BL0010`, `BL0012`, `BL0016`.
- Remediation: Set `AnalysisLevel` and `AnalysisMode` (for example `latest-recommended`/`Recommended`) in root props, ensure exactly one analyzer mechanism, and promote agreed diagnostics.
- Acceptance criterion: `rg -n 'AnalysisLevel|AnalysisMode' Directory.Build.props` shows the pins; `dotnet build ArggonStores.slnx` runs analyzers with the pinned level (verified by a deliberate analyzer violation failing under the configured severity).
- Effort/risk: S / low — adjust severity pins after enabling to control noise.
- Depends on: none.

### BL-012 (B3) Add deterministic build and SourceLink properties
- Why: `Directory.Build.props:1-9` lacks `Deterministic`, `ContinuousIntegrationBuild`, `PublishRepositoryUrl`, `EmbedUntrackedSources`, `DebugType`, and SourceLink configuration; `Directory.Packages.props:7-61` has no SourceLink package.
- Remediation: Add `<Deterministic>true</Deterministic>`, `<ContinuousIntegrationBuild Condition="'$(CI)'=='true'">true</ContinuousIntegrationBuild>`, `<PublishRepositoryUrl>true</PublishRepositoryUrl>`, `<EmbedUntrackedSources>true</EmbedUntrackedSources>`, and one `<DebugType>embedded</DebugType>` strategy; rely on the net11 SDK SourceLink or add a current provider package.
- Acceptance criterion: `rg -n 'Deterministic|ContinuousIntegrationBuild|PublishRepositoryUrl|EmbedUntrackedSources|DebugType' Directory.Build.props` shows the properties; two Release builds with `ContinuousIntegrationBuild=true` produce identical assembly hashes (recorded in the PR).
- Effort/risk: S / low — verify symbol package/debug type compatibility with deployment.
- Depends on: none.

### BL-013 (B5) Add a BenchmarkDotNet harness with MemoryDiagnoser
- Why: `ArggonStores.slnx:1-13` has no benchmark project; `Directory.Packages.props:7-61` has no `BenchmarkDotNet` version; `rg -n 'BenchmarkDotNet|MemoryDiagnoser|\[Benchmark\]' . --glob '!evals/**' --glob '!docs/**'` returns zero matches.
- Remediation: Add `tests/ArggonStores.Benchmarks` referencing `BenchmarkDotNet`, annotate with `[MemoryDiagnoser]`, and benchmark a real hot path (checkout/cart pricing or critical DTO serialization); pin the package version in `Directory.Packages.props`.
- Acceptance criterion: `rg -n 'BenchmarkDotNet|MemoryDiagnoser|\[Benchmark\]' tests/ArggonStores.Benchmarks` shows all three; `dotnet run -c Release --project tests/ArggonStores.Benchmarks -- --filter '*'` emits a benchmark table with allocated bytes.
- Effort/risk: M / medium — requires a stable, representative hot-path benchmark.
- Depends on: none.

### BL-014 (B5) Add an allocation budget for a critical endpoint
- Why: `.github/workflows/ci.yml:74-168` runs tests and a coverage gate only; `rg -n 'GetAllocatedBytesForCurrentThread|GetTotalAllocatedBytes' tests` returns zero matches; no allocation budget exists.
- Remediation: Add a test (or benchmark gate) that measures `GC.GetAllocatedBytesForCurrentThread` around a critical endpoint/path and asserts it stays under an explicit byte budget; run it in CI.
- Acceptance criterion: `rg -n 'GetAllocatedBytesForCurrentThread' tests` shows the budget assertion; `dotnet test --filter AllocationBudget` passes at the budget and fails when the budget is deliberately lowered (recorded locally).
- Effort/risk: M / medium — budgets can be noisy; pin the job/configuration.
- Depends on: BL-013 (benchmark project/pattern).

### BL-015 (B6) Wire the TRX guard into CI test steps
- Why: `.github/workflows/ci.yml:82-83` writes TRX files but never invokes `scripts/test-with-trx-guard.sh`; the guard at `scripts/test-with-trx-guard.sh:38-91` is only self-tested in `scripts/ci/run-merge-harnesses.sh:57`.
- Remediation: Replace the bare `dotnet test` invocations in `ci.yml`/`ci-local.yml` with `scripts/test-with-trx-guard.sh --results-dir "$RESULTS_DIR" ...` or add a post-test step that parses TRX counters and fails on missing/truncated/aborted results; keep the coverage gate.
- Acceptance criterion: `rg -n 'test-with-trx-guard.sh' .github/workflows/ci.yml` shows the invocation; a truncated/aborted TRX fixture fails the workflow check (verified via `scripts/tests/test-with-trx-guard.test.sh` and a workflow test).
- Effort/risk: S / low — the guard script already exists and is tested.
- Depends on: none.

## Phase 2 — observability, diagnostics, source generation, UI isolation, and API contracts

### BL-016 (B4) Add a domain ActivitySource and register it with tracing
- Why: `rg -n 'ActivitySource|StartActivity' src aspire --glob '*.cs'` returns zero matches; `aspire/ArggonStores.ServiceDefaults/Extensions.cs:43-48` registers only framework instrumentation.
- Remediation: Add a named `ActivitySource` (for example `ArggonStores.Application`), start spans around checkout/order/payment business operations, and register it via `.AddSource("<name>")` in the tracing pipeline.
- Acceptance criterion: `rg -n 'new ActivitySource|StartActivity|AddSource\(' src aspire` shows source creation, span usage, and `AddSource` registration; an `ActivityListener` integration test captures a span for a business operation.
- Effort/risk: M / medium — avoid high-cardinality span tags.
- Depends on: none.

### BL-017 (B5) Add a diagnostics runbook for counters, trace, and gcdump
- Why: `rg -n 'dotnet-counters|dotnet-trace|dotnet-gcdump|dotnet-monitor' docs/runbooks scripts .github README.md SELF_HOSTING.md CONTRIBUTING.md` returns zero matches; `.github/workflows/ci.yml:74-168` has no diagnostics step and `docs/runbooks/` has no diagnostics runbook.
- Remediation: Add `docs/runbooks/diagnostics.md` with exact rerunnable commands for `dotnet-counters monitor`, `dotnet-trace collect`, and `dotnet-gcdump collect` against the API process/container, plus capture/retention notes.
- Acceptance criterion: `rg -n 'dotnet-counters|dotnet-trace|dotnet-gcdump' docs/runbooks` shows all three commands in the new runbook.
- Effort/risk: S / low — documentation/runbook only.
- Depends on: none.

### BL-018 (B5) Add a JsonSerializerContext for critical DTO serialization
- Why: `src/blazor/ArggonStores.Web/Services/ApiClient.cs:191` uses `JsonSerializer.Deserialize<T>(body, jsonOptions)!`; `src/api/ArggonStores.Api/Program.cs:89-95` configures MVC JSON without a source-generated resolver; `rg -n 'JsonSerializerContext|JsonSerializable' src aspire` returns zero matches.
- Remediation: Add a source-generated `JsonSerializerContext` for critical Shared DTOs and wire it into API MVC JSON options (`TypeInfoResolver`) and Web `ApiClient` serialization; keep existing `[GeneratedRegex]` usage.
- Acceptance criterion: `rg -n 'JsonSerializerContext|JsonSerializable' src` shows the context and `TypeInfoResolver`/serializer usage; `dotnet build` succeeds and serialization tests pass.
- Effort/risk: M / medium — verify polymorphic/enum converters remain equivalent.
- Depends on: BL-009 (Shared DTO home).

### BL-019 (B6) Default bUnit JS interop to Strict
- Why: `tests/ArggonStores.Web.Tests/Common/StorefrontTestServices.cs:19` sets `ctx.JSInterop.Mode = JSRuntimeMode.Loose;`; 71 test files use Loose versus 3 using Strict (`tests/ArggonStores.Web.Tests/Components/UI/ToastTest.cs:282` is compliant).
- Remediation: Change the default test setup to `JSRuntimeMode.Strict`, register explicit JS module/handler setups where tests need them, and keep Loose only as a justified per-test exception.
- Acceptance criterion: `rg -n 'JSRuntimeMode.Loose' tests/ArggonStores.Web.Tests` shows no shared helper default and remaining Loose uses are explicit per-test exceptions; `dotnet test tests/ArggonStores.Web.Tests` passes.
- Effort/risk: M / medium — many component tests need explicit JSInterop setup.
- Depends on: none.

### BL-020 (B7) Version the external API before federation clients depend on it
- Why: `src/api/ArggonStores.Api/Controllers/FederationController.cs:16` is `[Route("api/federation")]`; external self-hosted federation clients call `/api/federation/*` per `docs/adr/0018-self-hosted-cloud-federation.md:24-26` and `docs/en/api-reference/README.md:189-193`; `rg -n 'AddApiVersioning|ApiVersion\b|ReportApiVersions|MapToApiVersion' src --glob '*.cs'` returns zero matches.
- Remediation: Add `AddApiVersioning`/`AddApiExplorer` with a versioned route prefix or explicit versioned federation contract, expose `ReportApiVersions`, and document deprecation/version negotiation for self-hosted clients.
- Acceptance criterion: `rg -n 'AddApiVersioning|ApiVersion|ReportApiVersions' src/api` shows registration and versioned routes; API tests resolve the versioned route and the deprecation/compatibility path is documented.
- Effort/risk: M / high — route change affects deployed self-hosted federation clients; coordinate rollout.
- Depends on: none.

### BL-021 (B7) Centralize RFC 9457 ProblemDetails including the 500 handler
- Why: `src/api/ArggonStores.Api/Program.cs:733` uses `UseExceptionHandler` writing custom JSON `{ error, statusCode, traceId }` at `:748-752` with `application/json`; `rg -n 'AddProblemDetails' src --glob '*.cs'` returns zero matches; plain error results remain at `src/api/ArggonStores.Api/Controllers/StorefrontController.cs:392` and duplicated ProblemDetails builders at `src/api/ArggonStores.Api/Controllers/PlatformAdminController.cs:215`.
- Remediation: Register `AddProblemDetails()` and a central exception/status-code pipeline emitting `application/problem+json` (including 500), replace plain `BadRequest(string)`/`Conflict(string)` results and duplicated per-controller builders with the shared mapper.
- Acceptance criterion: `rg -n 'AddProblemDetails' src/api` shows registration; integration tests assert 500, 400, 404/409 responses have `Content-Type: application/problem+json` with `type`/`title`/`status`/`detail`; `rg -n 'return BadRequest\("|return Conflict\("' src/api/ArggonStores.Api/Controllers` returns no remaining plain-string error results (or documented exceptions).
- Effort/risk: M / medium — clients/tests asserting current error bodies need updates.
- Depends on: none.
