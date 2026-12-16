# Improvement backlog — ordered, checkable

Date: 2026-12-15. Ordered highest priority first. Each item states Priority/Effort/Risk,
an exact acceptance check (command or grep that proves done), concrete files touched
(`future code change` where no file exists yet), and its evidence link (catalog row in
SYNTHESIS.md, dossier finding, baseline gap). No code change is applied by this task;
this file is the backlog only. Blocked items need the matching decision in
SYNTHESIS.md > Product decisions needed before starting.

## P0

- [ ] Remove PendingModelChangesWarning suppression from runtime and design-time options
  - Priority/Effort/Risk: P0 / S / High — SYNTHESIS S26.
  - Acceptance: `rg -n "PendingModelChangesWarning" src --glob '*.cs'; echo exit:$?` prints nothing and exit 1; then a build with a deliberately stale model snapshot fails (record the failing command output in the PR).
  - Files touched: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:72, src/api/ArggonStores.Infrastructure/Data/PosDbContextFactory.cs:40 (future code change).
  - Evidence: A3 Finding 31 (migrations/index.md) + B3 Finding 1-2 gap at ServiceCollectionExtensions.cs:72.

- [ ] Add a fallback authorization policy requiring authentication by default
  - Priority/Effort/Risk: P0 / S / Medium — SYNTHESIS S38. Blocked: anonymous-endpoint audit.
  - Acceptance: `rg -n "FallbackPolicy" src/api/ArggonStores.Api --glob '*.cs'` shows the registration; `rg -n "AllowAnonymous" src/api/ArggonStores.Api --glob '*.cs' | wc -l` is unchanged except audited public reads; an unauthenticated request to a metadata-less test endpoint returns 401 (paste the curl result in the PR).
  - Files touched: src/api/ArggonStores.Api/Program.cs:453 (future code change).
  - Evidence: A2 Finding 17 (policies.md) + B3 Finding 21 gap at Program.cs:453.

- [ ] Add class-level [RequireStore] to Cash and Categories controllers (or prove an equivalent policy and record it)
  - Priority/Effort/Risk: P0 / S / Low — SYNTHESIS S39.
  - Acceptance: `rg -n "RequireStore" src/api/ArggonStores.Api/Controllers/CashController.cs src/api/ArggonStores.Api/Controllers/CategoriesController.cs` prints one class-level hit per file; existing Api.Tests pass.
  - Files touched: src/api/ArggonStores.Api/Controllers/CashController.cs:13, src/api/ArggonStores.Api/Controllers/CategoriesController.cs:12 (future code change).
  - Evidence: A2 Finding 29 (server-side authorization) + B2 Finding 40 gap at CashController.cs:13.

- [ ] Wrap every BeginTransactionAsync call site in the EF execution-strategy delegate
  - Priority/Effort/Risk: P0 / M / High — SYNTHESIS S22.
  - Acceptance: `rg -n "BeginTransactionAsync" src/api --glob '*.cs' -g '!**/Migrations/**' | wc -l` equals `rg -n "CreateExecutionStrategy" src/api --glob '*.cs' -g '!**/Migrations/**' | wc -l` excluding UnitOfWork.cs:23 itself, or every BeginTransaction site is listed in the PR with its strategy wrapper line; WebhookEventRepository.cs:156 path included explicitly.
  - Files touched: src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs:23 (pattern source) plus each of the 12 BeginTransactionAsync sites counted in B3 (future code change).
  - Evidence: A3 Findings 23-24 (transactions.md, connection-resiliency.md) + B3 Finding 12 gap (5 strategy sites vs 12 transactions).

- [ ] Replace the custom 500 handler and plain error results with one RFC 9457 ProblemDetails mapper
  - Priority/Effort/Risk: P0 / M / Medium — SYNTHESIS S35.
  - Acceptance: `rg -n "JsonSerializer.Serialize\(new" src/api/ArggonStores.Api/Program.cs; echo exit:$?` exit 1; `rg -n "new ProblemDetails" src/api/ArggonStores.Api --glob '*.cs' | wc -l` shows one central construction site (ErrorHttpMapper) with per-controller helpers at BillingController.cs:218, BillingReceptorController.cs:107, PlatformAdminController.cs:215 removed; Api.Tests error-shape tests pass.
  - Files touched: src/api/ArggonStores.Api/Program.cs:748, src/api/ArggonStores.Api/Extensions/ErrorHttpMapper.cs:25 (future code change).
  - Evidence: A2 Finding 7 (error-handling-api.md) + A1 Finding 26 + B3 Findings 15-16 gap at Program.cs:748.

- [ ] Unify DbUpdateConcurrencyException handling into refresh-from-database-and-retry for stock and cash paths
  - Priority/Effort/Risk: P0 / M / High — SYNTHESIS S21.
  - Acceptance: `rg -n "DbUpdateConcurrencyException" src/api/ArggonStores.Application --glob '*.cs'` shows the 4 former divergent catches (SaleService.cs:267, StoreSettingsService.cs:107, OrderService.cs:107, CashShiftService.cs:147) routed through one shared helper; a concurrency test with two contexts saving the same stock row passes on retry, not on blind failure.
  - Files touched: src/api/ArggonStores.Application/Sales/SaleService.cs:267, Stores/StoreSettingsService.cs:107, Orders/OrderService.cs:107, Stores/CashShiftService.cs:147 (future code change).
  - Evidence: A3 Findings 20-21 (concurrency.md) + B3 Finding 11 gap at SaleService.cs:267.

- [ ] Decide tenant null-bypass semantics and audit required navigations under the tenant filter
  - Priority/Effort/Risk: P0 / M / High — SYNTHESIS S24. Blocked: platform/background scope decision.
  - Acceptance: `rg -n "_tenant is null" src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs` exit 1 (bypass removed) OR the line remains with a test proving construction without ITenantContext throws; `rg -n "IgnoreQueryFilters" src` still exit 1; TenantQueryFilterTests plus a new required-navigation-drop test pass.
  - Files touched: src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:115, :1524 (future code change).
  - Evidence: A3 Findings 29-30 (filters.md) + B2 Finding 35 / B3 Finding 3 gap at PosDbContext.cs:115.

- [ ] Burn down the measured 167 warnings, then enable TreatWarningsAsErrors with the NU190x carve-out
  - Priority/Effort/Risk: P0 / M / High — SYNTHESIS S01, S06. Blocked: analyzer tier (S02).
  - Acceptance: `dotnet build ArggonStores.slnx` (user SDK per B1 Finding 20) prints `0 Warning(s)`; `rg -n "TreatWarningsAsErrors|NU190" Directory.Build.props` shows `TreatWarningsAsErrors=true` and NU1901-NU1904 in `WarningsNotAsErrors`; `.github/workflows/ci.yml:66` build step needs no extra flag change.
  - Files touched: Directory.Build.props:3 (future code change), plus each file behind the 167 warnings (Web.Tests 67, Web 47, Api.Tests 33, Infrastructure 17 per B1 Finding 19).
  - Evidence: A7 Findings F01/F02/F21 (arcade Directory.Build.props + ProjectDefaults.props) + B1 Findings 1, 19 gap at Directory.Build.props:3 and build.log:364.

- [ ] Require TRX proof for concurrent-local test runs; never trust the console exit code
  - Priority/Effort/Risk: P0 / S / Low — SYNTHESIS S67.
  - Acceptance: `rg -n "test-with-trx-guard" scripts/ci/run-local-ci.sh concurrent-local.runsettings.md` shows the guard as the only documented concurrent-local entry point; a truncated-run reproduction (simulate by filtering to a nonexistent test) exits non-zero under the guard.
  - Files touched: concurrent-local.runsettings.md:5 documentation already correct — verify scripts/test-with-trx-guard.sh exists (future code change only if missing).
  - Evidence: A1 Findings 28, 37 (dotnet-test-runner, unskip exit-code rule) + B1 Finding 16 gap at concurrent-local.runsettings.md:5.

## P1

- [ ] Gate every workflow file with pinned actionlint verified by SHA256 before execution
  - Priority/Effort/Risk: P1 / S / Low — SYNTHESIS S10.
  - Acceptance: `rg -n "actionlint" .github/workflows/` shows a pinned-version + `sha256sum -c` step in ci.yml; `./actionlint -shellcheck= -pyflakes= -color .github/workflows/*.yml; echo exit:$?` exit 0.
  - Files touched: .github/workflows/ci.yml:63 (future code change).
  - Evidence: A1 Finding 20 + A8 Finding 19 (actionlint.yml checksum) + B1 Finding 10 gap at ci.yml:63.

- [ ] Set persist-credentials: false on every actions/checkout step
  - Priority/Effort/Risk: P1 / S / Low — SYNTHESIS S11. Blocked: confirm no workflow needs persisted credentials.
  - Acceptance: `rg -n "uses: actions/checkout@" .github/workflows/` every hit is followed within 3 lines by `persist-credentials: false`; count compares equal via `rg -c "persist-credentials: false" .github/workflows/*.yml`.
  - Files touched: .github/workflows/ci.yml:31 and sibling workflow files (future code change).
  - Evidence: A8 Finding 20 (skill-validator.yml) + B1 Finding 18 gap at ci.yml:31.

- [ ] Produce and review an SPDX SBOM for every tagged release job, fail-closed on tags
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S12. Blocked: fail-closed vs continue-on-error for tags.
  - Acceptance: `.github/workflows/release.yml` contains an SBOM generation step and a review step downloading `manifest.spdx.json`; a dry-run release of the workflow config lists the SBOM artifact name and version matching the image tag.
  - Files touched: .github/workflows/release.yml:64 (future code change).
  - Evidence: A8 Findings F01/F02/F07 (SBOMGenerationGuidance.md, Dockerfile.syft) + B1 Finding 17 gap at release.yml:64.

- [ ] Verify container signatures by full digest and drop final images to a non-root user
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S13. Blocked: distroless vs current nginx final stage for Web.
  - Acceptance: `rg -n "^USER " src/api/ArggonStores.Api/Dockerfile src/blazor/ArggonStores.Web/Dockerfile` prints one USER line per final stage; `rg -n "sha256:" docker-compose.yml .github/workflows/release.yml | head` shows digest-pinned verification instructions (no mutable `latest` defaults).
  - Files touched: src/blazor/ArggonStores.Web/Dockerfile:4 area, src/api/ArggonStores.Api/Dockerfile, docker-compose.yml, .github/workflows/release.yml (future code change).
  - Evidence: A8 Findings F08-F11 (image-signatures.md, distroless.md, NativeAOT Dockerfile) + B4 gap at Dockerfile:4.

- [ ] Convert tracked read paths to no-tracking projections with only needed columns
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S19.
  - Acceptance: `rg -n "AsNoTracking" src/api/ArggonStores.Infrastructure/Repositories/CustomerRepository.cs` hit added; tracked base reads at Repository.cs:18/:23 either gain a no-tracking variant used by read-only callers or keep tracking with a call-site comment-equivalent code structure (type/test, no prose comments); query-translation tests pass.
  - Files touched: src/api/ArggonStores.Infrastructure/Repositories/CustomerRepository.cs:17, Repository.cs:18 (future code change).
  - Evidence: A3 Findings 9, 12, 13 + A1 Finding 25 + B3 Finding 4 gap at CustomerRepository.cs:17.

- [ ] Decide split vs single query per multi-collection read and remove the unmarked export include
  - Priority/Effort/Risk: P1 / M / High — SYNTHESIS S20. Blocked: per-read consistency decision.
  - Acceptance: `rg -n "AsSplitQuery|AsSingleQuery" src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs` shows an explicit marker on the export path at lines 181-182 too; a cartesian-result regression test on the export query passes within the chosen consistency contract.
  - Files touched: src/api/ArggonStores.Infrastructure/Repositories/OrderRepository.cs:181 (future code change).
  - Evidence: A3 Findings 14-16 (single-split-queries.md, efficient-querying.md) + B3 Finding 5 gap at OrderRepository.cs:181.

- [ ] Set-based ExecuteUpdate for atomic stock increments in place of load-and-save loops
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S23.
  - Acceptance: `rg -n "ExecuteUpdateAsync" src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs` hit added; concurrent-increment test (two contexts, same product) shows no lost update.
  - Files touched: src/api/ArggonStores.Infrastructure/Repositories/StoreInventoryRepository.cs (future code change; anchor SaleService.cs:187 per-item loop in B3 Finding 7).
  - Evidence: A3 Findings 26-27 (execute-insert-update-delete.md) + B3 Finding 7 gap at SaleService.cs:187.

- [ ] Decide startup MigrateAsync vs gated bundle/SQL deployment and document the chosen path in code structure
  - Priority/Effort/Risk: P1 / M / High — SYNTHESIS S25. Blocked: deployment-gate decision.
  - Acceptance: `rg -n "MigrateAsync|database update|bundle" src/api/ArggonStores.Api/Program.cs aspire/ArggonStores.AppHost/Program.cs` shows exactly one migration-apply path; a migration bundle or reviewed SQL script artifact is produced by CI (`dotnet ef migrations bundle` dry run recorded in PR).
  - Files touched: src/api/ArggonStores.Api/Program.cs:831, aspire/ArggonStores.AppHost/Program.cs (future code change).
  - Evidence: A3 Findings 31-33 (migrations index/managing/applying) + B3 Finding 9 gap at Program.cs:831.

- [ ] Remove EF Core package, EF types, and EF exception catches from the Application project
  - Priority/Effort/Risk: P1 / L / High — SYNTHESIS S31. Blocked: refactor scope approval.
  - Acceptance: `rg -n "Microsoft.EntityFrameworkCore" src/api/ArggonStores.Application --glob '*.cs' --glob '*.csproj'; echo exit:$?` exit 1; `rg -n "DbUpdateException|DbUpdateConcurrencyException" src/api/ArggonStores.Application --glob '*.cs'; echo exit:$?` exit 1; solution builds and Api.Tests pass.
  - Files touched: src/api/ArggonStores.Application/ArggonStores.Application.csproj:10, Common/IDbExceptionInspector.cs:7, and the 13 EF-importing files listed in B2 Validation V4 (future code change).
  - Evidence: A5 Findings 2-3 (eShop Domain/API composition) + B2 Findings 8-11 gap at Application.csproj:10.

- [ ] Move web and application DTOs into ArggonStores.Shared and delete the duplicates
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S32.
  - Acceptance: `rg -n "class StockVersionResponse|class AccessDto|class CapsDto|class EcommerceCartDto|class RefreshRequest|class LogoutRequest" src/blazor src/api/ArggonStores.Application; echo exit:$?` exit 1 for the moved definitions; `rg -n "StockVersionResponse" src/shared` hit exists; Web.Tests + Api.Tests pass.
  - Files touched: src/blazor/ArggonStores.Web/Models/Common.cs:101, Services/StoreAccessState.cs:200, src/api/ArggonStores.Application/Cart/EcommerceCartDto.cs:4, Auth/RefreshRequest.cs:5 (future code change).
  - Evidence: A5 Finding 3 (composition root / Shared leaf) + B2 Findings 15-19 gap at Common.cs:101.

- [ ] Add persisted idempotency records for payment and checkout commands
  - Priority/Effort/Risk: P1 / M / High — SYNTHESIS S33. Blocked: MediatR/outbox adoption decision.
  - Acceptance: `rg -n "Idempotency-Key" src/api/ArggonStores.Api --glob '*.cs' | wc -l` greater than 0 with header handling on sale creation; a duplicate-submit integration test (same key twice) creates one sale and returns the existing result (SalesController.cs:69 path).
  - Files touched: src/api/ArggonStores.Application/Sales/SaleService.cs:69 area, src/api/ArggonStores.Api/Controllers/SalesController.cs:69 (future code change).
  - Evidence: A5 Finding 30 (RequestManager.cs) + B3 Finding 13 gap at SaleService.cs:69.

- [ ] Publish supported/deprecated API versions on every response (ReportApiVersions)
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S34. Blocked: versioning scheme.
  - Acceptance: `rg -n "ReportApiVersions|AddApiVersioning" src/api/ArggonStores.Api --glob '*.cs'` hits present; a live response shows `api-supported-versions` header (paste curl -i output in PR).
  - Files touched: src/api/ArggonStores.Api/Program.cs (future code change; anchor route at StoresController.cs:28).
  - Evidence: A5 Findings 11-12 + A2 Finding 2 + B3 Finding 14 gap at StoresController.cs:28.

- [ ] Replace Swashbuckle with built-in AddOpenApi named documents, Development-only MapOpenApi, pinned OpenAPI 3.2
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S36. Blocked: Swashbuckle-vs-built-in decision.
  - Acceptance: `rg -n "AddOpenApi|MapOpenApi|OpenApiVersion" src/api/ArggonStores.Api/Program.cs` hits present; `rg -n "AddSwaggerGen|UseSwagger" src/api/ArggonStores.Api/Program.cs; echo exit:$?` exit 1; generated document reports version 3.2 (paste the JSON head in PR).
  - Files touched: src/api/ArggonStores.Api/Program.cs (future code change; gap anchor SalesController.cs:90 undocumented action).
  - Evidence: A2 Findings 8-10 (openapi overview/aspnetcore-openapi, OpenApiServiceCollectionExtensions.cs) + B3 Finding 19 gap at SalesController.cs:90.

- [ ] Add a GlobalLimiter covering authenticated actions without EnableRateLimiting and unify rejection shape
  - Priority/Effort/Risk: P1 / S / Low — SYNTHESIS S40. Blocked: per-surface limits decision.
  - Acceptance: `rg -n "GlobalLimiter" src/api/ArggonStores.Api --glob '*.cs'` hit present; rate-limit rejection returns ProblemDetails (same assertion as the ProblemDetails item) via a load test or WebApplicationFactory test.
  - Files touched: src/api/ArggonStores.Api/RateLimiting/RateLimiterPolicyExtensions.cs:104, Program.cs:762 (future code change).
  - Evidence: A2 Finding 11 (rate-limit.md) + B3 Finding 20 gap at Program.cs:762.

- [ ] Verify and fix UseOutputCache ordering after authentication/authorization with explicit per-endpoint policies
  - Priority/Effort/Risk: P1 / S / Low — SYNTHESIS S41. Blocked: measurement first (gap unproven in B1-B4).
  - Acceptance: first run `rg -n "UseOutputCache|UseAuthentication|UseAuthorization" src/api/ArggonStores.Api/Program.cs` and paste line order in the PR; after the fix the OutputCache line number is greater than both auth lines; `rg -n "CacheOutput" src/api/ArggonStores.Api/Controllers` lists each intended public endpoint.
  - Files touched: src/api/ArggonStores.Api/Program.cs (future code change).
  - Evidence: A2 Findings 12-13 (output.md) + A2 CONFLICT note (Program.cs:763/766/769) + B1-B4 gap unproven.

- [ ] Tag the self health check `live` and gate detailed health output to Development
  - Priority/Effort/Risk: P1 / S / Low — SYNTHESIS S42. Blocked: production probe path confirmation.
  - Acceptance: `rg -n "live|MapHealthChecks" aspire/ArggonStores.ServiceDefaults/Extensions.cs src/api/ArggonStores.Api/Program.cs` shows the live tag and environment gate; `/health/live` returns Healthy during a Postgres outage in a Testcontainers test while `/health/ready` does not.
  - Files touched: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Api/Program.cs:779 (future code change).
  - Evidence: A2 Findings 18-19 + A5 Findings 14-15 + B2 Finding 49 gap at Program.cs:779.

- [ ] Convert the manual Action-event cart/auth state contracts to EventCallback-based component contracts in touched components
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S44.
  - Acceptance: `rg -n "event Action" src/blazor/ArggonStores.Web/Services/Abstractions/ICartState.cs src/blazor/ArggonStores.Web/Services/Abstractions/IStorefrontCartState.cs src/blazor/ArggonStores.Web/Services/Abstractions/IAuthState.cs; echo exit:$?` exit 1 for converted contracts; bUnit tests for Cart/ProductSearch pass; `rg -n "\[Parameter\]"` mutation check via bUnit parameter-change test.
  - Files touched: src/blazor/ArggonStores.Web/Services/Abstractions/ICartState.cs:11 (future code change).
  - Evidence: A1 Finding 21 (author-component) + A2 Findings 23, 28 + B4 gap at ICartState.cs:11.

- [ ] Register named HttpClients through IHttpClientFactory for merchant and customer traffic
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S45. Blocked: factory migration blast radius.
  - Acceptance: `rg -n "IHttpClientFactory|AddHttpClient|AddHttpClient<" src/blazor/ArggonStores.Web --glob '*.cs'` hits present; `rg -n "new HttpClient" src/blazor/ArggonStores.Web/Program.cs` shows only the bootstrap client at :16 (DI singleton at :58 replaced); ApiClient.cs:15 constructor takes the factory-created client.
  - Files touched: src/blazor/ArggonStores.Web/Program.cs:58 (future code change).
  - Evidence: A1 Finding 23 (fetch-and-send-data) + A2 Finding 21 + B4 gap at Program.cs:58.

- [ ] Route component JS interop through service-owned async modules; delete direct component IJSRuntime injections
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S46.
  - Acceptance: `rg -n "@inject IJSRuntime" src/blazor --glob '*.razor' | wc -l` goes from 18 (B4) to 0; Toast.razor:3 and ModalDialog.razor:23 no longer inject IJSRuntime directly; Strict-mode bUnit tests for the touched components pass.
  - Files touched: src/blazor/ArggonStores.Web/Components/UI/Toast.razor:3, Components/UI/ModalDialog.razor:23 (future code change).
  - Evidence: A2 Finding 24 (javascript-interoperability) + A1 Finding 22 + B4 gap at Toast.razor:3.

- [ ] Fix unlinked form labels (for/id) on CashShifts and StoreSettings pages
  - Priority/Effort/Risk: P1 / S / Low — SYNTHESIS S47.
  - Acceptance: `rg -n "<label" src/blazor/ArggonStores.Web/Pages/CashShifts.razor src/blazor/ArggonStores.Web/Pages/StoreSettings.razor` every label line carries `for=` matching the following input/select `id=`; Axe label-rule E2E or A11yStaticUiTest assertion passes.
  - Files touched: src/blazor/ArggonStores.Web/Pages/CashShifts.razor:19, Pages/StoreSettings.razor:194 (future code change).
  - Evidence: A2 Finding 26 (validation.md role=alert) + A2 Finding 5 + B4 gap at CashShifts.razor:19.

- [ ] Make WASM cart/shift persistence explicit and ship a CSP containing wasm-unsafe-eval
  - Priority/Effort/Risk: P1 / M / High — SYNTHESIS S50. Blocked: persistence durability + CSP hosting owner.
  - Acceptance: a restart-survival test (save cart, reload WebAssembly session, assert cart restored) passes against LocalStorage.cs:16 storage; `rg -n "wasm-unsafe-eval" src/blazor .github docker-compose.yml` hit exists in the served headers/index template; app boots under the CSP in E2E.
  - Files touched: src/blazor/ArggonStores.Web/Services/LocalStorage.cs:16, wwwroot/index.html:58 area (future code change).
  - Evidence: A2 Findings 33, 30 (webassembly state, content-security-policy) + B4 gap at LocalStorage.cs:16.

- [ ] Source-generate JSON contexts for checkout/order DTOs with one sealed shared options instance
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S53. Blocked: custom-converter compatibility check (A4 strict-compatibility conflict).
  - Acceptance: `rg -n "JsonSerializerContext|GetTypeInfo<" src/api src/shared src/blazor --glob '*.cs' | head` hits present for checkout DTOs; `rg -n "JsonSerializer.Serialize\(new" src/api/ArggonStores.Api/Program.cs; echo exit:$?` exit 1 (500 handler uses the context); serialization round-trip tests pass.
  - Files touched: src/api/ArggonStores.Api/Program.cs:748, src/blazor/ArggonStores.Web/Program.cs:56 (future code change).
  - Evidence: A4 Findings 9-11 + A1 Finding 29 + B3 Finding 16 / B4 gap at Program.cs:748 and Program.cs:56.

- [ ] Inject TimeProvider in expiry/reservation/session code paths that currently read the system clock directly
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S54. Measurement first.
  - Acceptance: first run `rg -n "DateTime\.Now|DateTime\.UtcNow|DateTimeOffset\.Now|Guid\.NewGuid\(\)" src --glob '*.cs' | head -n 50` and paste the count in the PR; after the change the counted sites in touched paths are zero and use injected `TimeProvider.System` in production registration; fake-clock unit tests pass.
  - Files touched: future code change at the sites the measurement grep returns (none named in B1-B4 — gap unproven).
  - Evidence: A4 Finding 12 (TimeProvider.cs) + A1 Finding 27 (testability seams) + B1-B4 gap unproven.

- [ ] Centralise Activity/Meter creation via IMeterFactory around checkout and payment operations
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S57. Blocked: production diagnostics exposure.
  - Acceptance: `rg -n "IMeterFactory|ActivitySource|Meter\(" src --glob '*.cs' | head` shows one central registration; a `dotnet-counters monitor` capture (command pasted in PR) shows the new POS counters; trace contains checkout/payment spans end to end.
  - Files touched: future code change (no central telemetry file cited in B1-B4 — gap unproven; candidate home src/api/ArggonStores.Api/Program.cs registration).
  - Evidence: A4 Findings 19, 21, 28-32 (Activity.cs, IMeterFactory.cs, profiling workflow, dotnet-monitor README) + B1-B4 gap unproven.

- [ ] Declare the public API surface in PublicAPI.txt with RS rules at error severity for Shared
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S03, S61. Blocked: shipped-vs-internal surface decision.
  - Acceptance: `ls src/shared/ArggonStores.Shared/PublicAPI.Shipped.txt src/shared/ArggonStores.Shared/PublicAPI.Unshipped.txt` both exist (or the single chosen layout); `rg -n "RS0051|RS0052|RS0053" .editorconfig` hits present; removing a public member in a scratch branch fails the build with RS0016 (paste output).
  - Files touched: .editorconfig, src/shared/ArggonStores.Shared/ (future code change; anchor ArggonStores.Shared.csproj:12).
  - Evidence: A7 Finding F07 + A6 Findings F18-F19 (PublicApiAnalyzers.md) + B1 gap at ArggonStores.Shared.csproj:12.

- [ ] Extend the coverage gate beyond Domain/Application or record the two-assembly scope as an explicit decision
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S69. Blocked: Web/Infrastructure thresholds.
  - Acceptance: `rg -n "Include|ArggonStores.Web|ArggonStores.Infrastructure" coverlet.runsettings` shows the decided include list; `.github/workflows/ci.yml:119` thresholds match `coverlet.runsettings:8` assemblies exactly; ci-local.yml:83 duplicate removed or generated from one source.
  - Files touched: coverlet.runsettings:8, .github/workflows/ci.yml:119 (future code change).
  - Evidence: A1 Finding 28 (dotnet-test-runner coverage references) + B1 Finding 11 / B4 gap at coverlet.runsettings:8.

- [ ] Switch bUnit JSInterop to Strict mode in component tests that exercise JS contracts
  - Priority/Effort/Risk: P1 / M / Low — SYNTHESIS S68.
  - Acceptance: `rg -c "JSRuntimeMode.Strict" tests/ArggonStores.Web.Tests` total is at least the Loose total in touched suites and `rg -n "JSRuntimeMode.Loose" tests/ArggonStores.Web.Tests/Pages tests/ArggonStores.Web.Tests/Components` returns no hits in converted files; suite passes.
  - Files touched: tests/ArggonStores.Web.Tests/Pages/WithdrawalRequestsPageTest.cs:17 (future code change).
  - Evidence: A1 Finding 27 (test-review) + A2 Finding 24 + B4 gap at WithdrawalRequestsPageTest.cs:17 (73 Loose vs 14 Strict).

- [ ] Add validate-on-start IValidateOptions validators for payment, tax, and retention options
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S73.
  - Acceptance: `rg -n "IValidateOptions|AddOptionsWithValidateOnStart|ValidateOnStart" src --glob '*.cs'` hits present for each money-affecting options type; deliberately invalid options fail startup before the first request (paste startup failure output).
  - Files touched: src/api/ArggonStores.Api/Program.cs:318 area (future code change; pattern source PlatformMercadoPagoStartupValidator).
  - Evidence: A5 Findings 19-20, 28 (HttpStandardResilienceOptionsCustomValidator.cs) + B2 Finding 29 gap at Program.cs:318.

- [ ] Declare WaitFor dependency edges and https+http logical names in the AppHost
  - Priority/Effort/Risk: P1 / M / Medium — SYNTHESIS S70. Blocked: startup-order change approval.
  - Acceptance: `rg -n "WaitFor\(|https\+http://" aspire/ArggonStores.AppHost/Program.cs` hits present for the database (and event/store resources); `dotnet run --project aspire/ArggonStores.AppHost` dry start reaches healthy API (paste readiness lines).
  - Files touched: aspire/ArggonStores.AppHost/Program.cs (future code change; anchor AppHost.csproj:20).
  - Evidence: A5 Findings 21-22, 25 (WebApp Extensions.cs, AppHost.cs, eShopSupport Program.cs) + B2 Finding 7 gap at AppHost.csproj:20.

- [ ] Roll out standard resilience per HttpClient with explicit MercadoPago timeout overrides
  - Priority/Effort/Risk: P1 / M / High — SYNTHESIS S72. Blocked: per-client rollout decision.
  - Acceptance: `rg -n "AddStandardResilienceHandler|AddServiceDiscovery" aspire/ArggonStores.ServiceDefaults src --glob '*.cs'` hits present; MercadoPago client options set attempt/total timeouts explicitly (grep shows non-default values); a timeout integration test fails fast instead of hanging.
  - Files touched: aspire/ArggonStores.ServiceDefaults/Extensions.cs, src/api/ArggonStores.Infrastructure/Billing/PlatformMercadoPagoClient.cs:16 area (future code change).
  - Evidence: A5 Findings 13, 17, 18 (eShop ServiceDefaults, StandardResilience.cs, HttpStandardResilienceOptions.cs) + B2 gap at ArggonStores.Api.csproj:30.

## P2

- [ ] Pin AnalysisMode (or per-rule severities) and raise IDE0055 to warning in .editorconfig
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S02. Blocked: tier decision (do not copy all three upstream mechanisms).
  - Acceptance: `rg -n "AnalysisMode|IDE0055|IDE0161" Directory.Build.props .editorconfig` shows exactly one mechanism; `dotnet build ArggonStores.slnx` passes with the chosen severity set.
  - Files touched: Directory.Build.props:3, .editorconfig:31 (future code change).
  - Evidence: A7 Findings F03-F06, F09-F10 + B1 Finding 5 gap at .editorconfig:31.

- [ ] Enable reproducible-build properties (PublishRepositoryUrl, ContinuousIntegrationBuild, EmbedUntrackedSources) with one DebugType choice
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S04. Blocked: embedded vs portable.
  - Acceptance: `rg -n "PublishRepositoryUrl|ContinuousIntegrationBuild|EmbedUntrackedSources|DebugType" Directory.Build.props` all four hits present; a CI build produces binaries whose PDB/source-link resolves to the exact commit (paste debugger or `strings` evidence).
  - Files touched: Directory.Build.props:3 (future code change).
  - Evidence: A7 Findings F12-F13, F16 + A8 Findings F05, F13 + B1 absent-settings gap at Directory.Build.props:3.

- [ ] Disable implicit NuGet fallback folders and rely on SDK Source Link (no provider packages)
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S05.
  - Acceptance: `rg -n "DisableImplicitNuGetFallbackFolder|DisableImplicitLibraryPacksFolder" Directory.Build.props` hits present; clean-restore build in an empty NuGet cache succeeds (`dotnet restore` with a temp `--packages` dir, paste exit code).
  - Files touched: Directory.Build.props:3 (future code change).
  - Evidence: A7 Findings F14-F15 + A8 Finding 14 + B1 Finding 3 gap at nuget.config:4.

- [ ] Add a monthly versionsweeper workflow with a 120-day horizon and a SUPPORT.md policy line
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S07. Blocked: SUPPORT.md wording.
  - Acceptance: `rg -n "versionsweeper|cron" .github/workflows/ dotnet-versionsweeper.json` hits present with `outOfSupportWithinDays: 120` and cron `0 0 1 * *`; workflow dry-runs green on net11.0 targets.
  - Files touched: .github/workflows/ (new file, future code change), dotnet-versionsweeper.json (new file), SUPPORT.md (future code change).
  - Evidence: A7 Findings F17-F19 + B1 Finding 2 gap at global.json:3.

- [ ] Bound Dependabot NuGet proposals (open-pull-requests-limit 5) and confirm weekly actions updates
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S08.
  - Acceptance: `rg -n "open-pull-requests-limit" .github/dependabot.yml` hit present under the nuget ecosystem; `rg -n "github-actions" -A2 .github/dependabot.yml` shows weekly interval.
  - Files touched: .github/dependabot.yml:3 (future code change).
  - Evidence: A8 Finding 6 (arcade dependabot.yml) + A7 Finding F22 + B1 Finding 18 gap at dependabot.yml:3.

- [ ] Verify branch protection on default and release branches via the GitHub API and record the result
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S15. Blocked: org settings access.
  - Acceptance: `gh api repos/Arggon/ArggonStores/branches/main/protection --jq .required_status_checks` (repo name per `git remote get-url origin`) returns checks instead of 404; paste the JSON (redacted) into the PR. If 404, the protection rule is created and the same command then succeeds.
  - Files touched: no repo file (GitHub settings; future code change = settings change only).
  - Evidence: A8 Findings F15-F16 (org-policy PR19/PR20) + B1-B4 gap unproven.

- [ ] Install the read-only MSBuild Quality Review agentic workflow pinned, with source and lock committed
  - Priority/Effort/Risk: P2 / M / Low — SYNTHESIS S16. Blocked: exclusion tuning for bin/obj/artifacts paths.
  - Acceptance: `ls .github/workflows/*msbuild* agentic-workflows/` (source outside workflows plus generated lock committed) present; a test PR touching Directory.Build.props receives at most one COMMENT review with at most 10 findings and no PR-code checkout (paste the review link).
  - Files touched: .github/workflows/ (new files, future code change).
  - Evidence: A1 Findings 33, 35 (agentic-workflows README, msbuild-quality-review README) + B1 Finding 10 gap at ci.yml:66.

- [ ] Measure a cold/warm build baseline with binlogs before any build optimisation work
  - Priority/Effort/Risk: P2 / M / Low — SYNTHESIS S16 (binlog half).
  - Acceptance: binlog artifacts from one CI run exist (`find . -name '*.binlog' | head` after a `-bl` build) with cold/warm/no-op timings recorded in the PR; no build change lands without the baseline numbers.
  - Files touched: .github/workflows/ci.yml:66 only if `-bl` is added (future code change).
  - Evidence: A1 Finding 34 (build-failure-analysis binlog pattern) + B1 Finding 19 measured build (49.08 s) gap at ci.yml:66.

- [ ] Audit DbContext pooling with a tenant-safe factory prototype; keep plain AddDbContext until measured
  - Priority/Effort/Risk: P2 / L / High — SYNTHESIS S17, S18. Blocked: measurement budget; expected outcome is documented no-pool decision.
  - Acceptance: a benchmark harness comparing pooled vs scoped registration on POS-shaped queries exists under tests/ (future code change) with results pasted; acceptance is met by either (a) pooled factory with per-rental ITenantContext injection and tenant-leak test passing, or (b) a recorded decision keeping `AddDbContext` at ServiceCollectionExtensions.cs:65 with the numbers attached.
  - Files touched: src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:65 (future code change only under outcome (a)).
  - Evidence: A3 Findings 5-8 (efcore extensions, advanced-performance-topics, PooledDbContextFactory) + B3 Finding 1 gap at ServiceCollectionExtensions.cs:65.

- [ ] Adopt QueryStateView for loading/error/empty branches page by page (Reports is the only current usage)
  - Priority/Effort/Risk: P2 / M / Medium — SYNTHESIS S44 (state-branch half).
  - Acceptance: `rg -n "QueryStateView" src/blazor/ArggonStores.Web/Pages --glob '*.razor' | wc -l` increases beyond the single Reports.razor:33 usage per converted page; converted page bUnit tests assert loading, empty, and error renders.
  - Files touched: src/blazor/ArggonStores.Web/Pages/Dashboard.razor:22 first (future code change).
  - Evidence: A1 Finding 21 (loading/empty/loaded/error companion rule) + A2 Finding 23 + B4 gap at Dashboard.razor:22.

- [ ] Split Orders.razor and ProductFormModal.razor code-behind from inline @code blocks
  - Priority/Effort/Risk: P2 / L / Medium — SYNTHESIS S44. Blocked: split-vs-inline policy.
  - Acceptance: `rg -n "@code" src/blazor/ArggonStores.Web/Pages/Orders.razor src/blazor/ArggonStores.Web/Components/ProductFormModal.razor; echo exit:$?` exit 1; `wc -l` on the extracted .razor.cs files recorded; existing page tests pass unchanged.
  - Files touched: src/blazor/ArggonStores.Web/Pages/Orders.razor:555, Components/ProductFormModal.razor:313 (future code change).
  - Evidence: A1 Finding 21 + A2 Findings 23, 28 + B4 gap at Orders.razor:555 (885 lines inline).

- [ ] Measure allocation hot paths (checkout, search) with BenchmarkDotNet including MemoryDiagnoser before pool/Span changes
  - Priority/Effort/Risk: P2 / M / Low — SYNTHESIS S51, S56. Measurement first; no production change in this item.
  - Acceptance: a benchmark project or harness exists (future code change, not in ArggonStores.slnx:2 list) whose run output table includes Allocated/Gen0 columns (proves MemoryDiagnoser was explicitly enabled) and Mean/StdDev per StatisticColumn; paste the results table.
  - Files touched: future code change (new benchmark harness; no B-cited path).
  - Evidence: A4 Findings 1-5, 23-27 + B1 Finding 9 gap at ArggonStores.slnx:2 + B1-B4 gap unproven for allocations.

- [ ] Land the first project skill at .opencode/skills/<id>/SKILL.md with router description and paired eval
  - Priority/Effort/Risk: P2 / M / Low — SYNTHESIS S63, S64. Blocked: which skill lands first.
  - Acceptance: `ls .opencode/skills/<id>/SKILL.md tests/<plugin>/<id>/eval.yaml` both exist; `awk 'length($0)<500' .opencode/skills/<id>/SKILL.md | wc -l` body under 500 lines; frontmatter shows kebab `name` matching the directory and a USE FOR / DO NOT USE FOR description; eval has at least 5 stimuli (7-8 budgeted) per A1 Finding 11.
  - Files touched: .opencode/skills/<id>/SKILL.md, tests/<plugin>/<id>/eval.yaml (future code change; verified OpenCode project path per TASK12).
  - Evidence: A1 Findings 1-5, 9-11, 13, 15-16 (CONTRIBUTING.md, create-skill, create-skill-test) + B1-B4 gap unproven (run `ls .opencode/skills` first).

- [ ] Record the dotnet-counters to dotnet-trace to gcdump incident runbook in repo docs
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S57 (diagnostics half).
  - Acceptance: the runbook file (future code change, e.g. docs/runbooks/diagnostics.md) contains the exact `dotnet-counters monitor`, `dotnet-trace collect --providers Microsoft-Windows-DotNETRuntime`, and `dotnet-gcdump collect` commands; each command was executed once against a local API process with output pasted in the PR.
  - Files touched: docs/runbooks/diagnostics.md (future code change).
  - Evidence: A4 Findings 28-31 (profiling-workflow, diagnostics instructions) + B1-B4 gap unproven.

- [ ] Run the naming and nullability audit greps and record counts before any rename work
  - Priority/Effort/Risk: P2 / S / Low — SYNTHESIS S58, S59. Measurement first.
  - Acceptance: PR body contains outputs of `rg -n "class [a-z]|interface [a-z]" src/shared src/api --glob '*.cs' | wc -l` (PascalCase violations) and a Try-method annotation sample (`rg -n "bool Try" src --glob '*.cs' | head`); counts are recorded even if zero — zero is a passing measurement, not a skipped item.
  - Files touched: no code change unless the audit proves violations (then future code change at the counted sites).
  - Evidence: A6 Findings F01-F05, F06-F10 (framework-design-guidelines-digest, nullability.md) + B3 Finding 17 anchor at RefreshRequest.cs:7.
