# B2 — Baseline architecture and boundaries

## Sources

- Citation format is `path:line` followed by a short snippet copied from that line; every finding below carries at least one such citation.
- `ARCHITECTURE.md:34` — "`ArggonStores.Domain/` # Pure domain model (entities, Money, rules; zero project refs)"
- `ARCHITECTURE.md:37` — "`ArggonStores.Api/` # Composition root, 26 controllers, SignalR hub, hosted services, Dockerfile"
- `ARCHITECTURE.md:41` — "`ArggonStores.Shared/` # Canonical DTOs & money-formatting helpers shared by API and Web"
- `ARCHITECTURE.md:56` — "Do **not** put DTOs in Blazor `Models/` — extend `ArggonStores.Shared`."
- `ARCHITECTURE.md:60` — "`Api` → `Application` → `Domain`; `Infrastructure` implements `Application`/`Domain` abstractions and is wired in `Api`'s composition root. `Domain` references no other project."
- `ARCHITECTURE.md:62` — "every store-scoped query/endpoint enforces store ownership (`[RequireStore]` / store claim)"
- `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:9` — "`Canonical DTO definitions shared by the ArggonStores API and Blazor WASM frontend. Contains all request/response types for auth, products, sales, stores, inventory, e-commerce, and dashboard features.`"
- `docs/adr/0017-open-source-free-merchant-model.md:3` — "`- **Status:** Accepted`"
- `docs/adr/0018-self-hosted-cloud-federation.md:3` — "`- **Status:** Accepted`"
- `docs/adr/0019-provider-neutral-compose-deployment.md:3` — "`- **Status:** Accepted`"

## Findings

1. Domain is a leaf project with no project or package references beyond test visibility: `src/api/ArggonStores.Domain/ArggonStores.Domain.csproj:10` — "`<InternalsVisibleTo Include=\"ArggonStores.Tests\" />`" and `src/api/ArggonStores.Domain/ArggonStores.Domain.csproj:13` — "`</Project>`" (the file has no `ProjectReference` item; see Validation V2).
2. Application references Domain and Shared: `src/api/ArggonStores.Application/ArggonStores.Application.csproj:4` — "`<ProjectReference Include=\"..\\ArggonStores.Domain\\ArggonStores.Domain.csproj\" />`"; `src/api/ArggonStores.Application/ArggonStores.Application.csproj:5` — "`<ProjectReference Include=\"..\\..\\shared\\ArggonStores.Shared\\ArggonStores.Shared.csproj\" />`".
3. Infrastructure references Application and Domain, so the adapter layer depends inward on the abstractions it implements: `src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj:44` — "`<ProjectReference Include=\"..\\ArggonStores.Application\\ArggonStores.Application.csproj\" />`"; `src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj:45` — "`<ProjectReference Include=\"..\\ArggonStores.Domain\\ArggonStores.Domain.csproj\" />`".
4. Api is the composition root referencing Application, Infrastructure and ServiceDefaults, and also takes EF Core directly: `src/api/ArggonStores.Api/ArggonStores.Api.csproj:28` — "`<ProjectReference Include=\"..\\ArggonStores.Application\\ArggonStores.Application.csproj\" />`"; `src/api/ArggonStores.Api/ArggonStores.Api.csproj:29` — "`<ProjectReference Include=\"..\\ArggonStores.Infrastructure\\ArggonStores.Infrastructure.csproj\" />`"; `src/api/ArggonStores.Api/ArggonStores.Api.csproj:30` — "`<ProjectReference Include=\"..\\..\\..\\aspire\\ArggonStores.ServiceDefaults\\ArggonStores.ServiceDefaults.csproj\" />`"; `src/api/ArggonStores.Api/ArggonStores.Api.csproj:12` — "`<PackageReference Include=\"Microsoft.EntityFrameworkCore\" />`".
5. Web references only Shared among product projects: `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:27` — "`<ProjectReference Include=\"..\\..\\shared\\ArggonStores.Shared\\ArggonStores.Shared.csproj\" />`".
6. Shared is a leaf with no project references: `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:9` — "`Canonical DTO definitions shared by the ArggonStores API and Blazor WASM frontend`" and `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:16` — "`</Project>`" (no `ProjectReference` item in the file; see Validation V2).
7. Aspire and script projects reference outward only as follows: `aspire/ArggonStores.ServiceDefaults/ArggonStores.ServiceDefaults.csproj:8` — "`<ProjectReference Include=\"..\\..\\src\\shared\\ArggonStores.Shared\\ArggonStores.Shared.csproj\" />`"; `aspire/ArggonStores.AppHost/AppHost.csproj:20` — "`<ProjectReference Include=\"..\\ArggonStores.ServiceDefaults\\ArggonStores.ServiceDefaults.csproj\" />`"; `scripts/ArggonStores.DbScripts/ArggonStores.DbScripts.csproj:20` — "`<ProjectReference Include=\"../../src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj\" />`".
8. VIOLATION (layering, package-level): Application takes EF Core as a direct package dependency, so Application is not persistence-agnostic: `src/api/ArggonStores.Application/ArggonStores.Application.csproj:10` — "`<PackageReference Include=\"Microsoft.EntityFrameworkCore\" />`".
9. VIOLATION (layering, type-level): the Application-defined exception-inspector abstraction exposes EF types in its signatures: `src/api/ArggonStores.Application/Common/IDbExceptionInspector.cs:1` — "`using Microsoft.EntityFrameworkCore;`"; `src/api/ArggonStores.Application/Common/IDbExceptionInspector.cs:7` — "`bool IsUniqueViolation(DbUpdateException exception);`"; `src/api/ArggonStores.Application/Common/IDbExceptionInspector.cs:8` — "`bool IsForeignKeyViolation(DbUpdateException exception);`".
10. VIOLATION (layering, wide): 13 Application files import EF Core directly (full list in Validation V4), including `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:6` — "`using Microsoft.EntityFrameworkCore;`", `src/api/ArggonStores.Application/Sales/SaleService.cs:11` — "`using Microsoft.EntityFrameworkCore;`", `src/api/ArggonStores.Application/Orders/OrderService.cs:11` — "`using Microsoft.EntityFrameworkCore;`", and `src/api/ArggonStores.Application/Cart/CartService.cs:9` — "`using Microsoft.EntityFrameworkCore;`".
11. VIOLATION (layering, handling): Application services catch EF exception types directly instead of only translating them behind `IDbExceptionInspector`: `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:57` — "`catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))`"; `src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:107` — "`catch (DbUpdateConcurrencyException)`"; `src/api/ArggonStores.Application/Sales/SaleService.cs:267` — "`catch (DbUpdateConcurrencyException ex)`".
12. No leak proven for project-level Infrastructure types into Application/Domain: the search in Validation V5 returned no `ArggonStores.Infrastructure` namespace use in Application/Domain; the only `Infrastructure` usings are third-party false positives `src/api/ArggonStores.Application/Stores/ReceiptService.cs:16` — "`using QuestPDF.Infrastructure;`" and `src/api/ArggonStores.Application/Billing/Constancia/ConstanciaDocumentPdf.cs:5` — "`using QuestPDF.Infrastructure;`".
13. No EF or DbContext leak proven in Domain: the searches in Validation V5/V6 returned exit 1 (no matches) for EF Core, `DbContext` and `ArggonStores.Infrastructure` under `src/api/ArggonStores.Domain`; the Domain tenancy contract is persistence-free at `src/api/ArggonStores.Domain/Tenancy/ITenantContext.cs:9` — "`Guid StoreId { get; }`".
14. No Api/Application/Domain/Infrastructure type leak proven in Web: the searches in Validation V7 returned exit 1 (no matches) for those namespaces under `src/blazor/ArggonStores.Web`, consistent with the single Shared reference at `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:27` — "`<ProjectReference Include=\"..\\..\\shared\\ArggonStores.Shared\\ArggonStores.Shared.csproj\" />`".
15. VIOLATION (DTO home, Web): a response DTO lives in Blazor `Models/` despite `ARCHITECTURE.md:56` — "extend `ArggonStores.Shared`" — namely `src/blazor/ArggonStores.Web/Models/Common.cs:101` — "`public class StockVersionResponse`", consumed at `src/blazor/ArggonStores.Web/Services/StockVersionService.cs:38` — "`_apiClient.GetAsync<StockVersionResponse>($\"/api/stores/{storeId}/version\", ct)`".
16. VIOLATION (DTO home, Web): private wire DTOs duplicate the Shared contract inside a Web service: `src/blazor/ArggonStores.Web/Services/StoreAccessState.cs:200` — "`private sealed class AccessDto`"; `src/blazor/ArggonStores.Web/Services/StoreAccessState.cs:208` — "`private sealed class CapsDto`"; used at `src/blazor/ArggonStores.Web/Services/StoreAccessState.cs:159` — "`var dto = await _api.GetAsync<AccessDto>(\"/api/billing/access\", cancellationToken);`".
17. VIOLATION (DTO home, Application): a cart DTO is defined in Application while the Shared public cart DTO exists and the controller maps between them: `src/api/ArggonStores.Application/Cart/EcommerceCartDto.cs:4` — "`public class EcommerceCartDto`"; `src/shared/ArggonStores.Shared/Products/Ecommerce.cs:160` — "`public record PublicCartDto`"; `src/api/ArggonStores.Api/Controllers/StorefrontController.cs:143` — "`var publicCart = new PublicCartDto`".
18. VIOLATION (DTO home, Application): staff refresh/logout request DTOs live in Application, split from the Shared auth responses: `src/api/ArggonStores.Application/Auth/RefreshRequest.cs:5` — "`public class RefreshRequest`"; `src/api/ArggonStores.Application/Auth/LogoutRequest.cs:5` — "`public class LogoutRequest`"; `src/shared/ArggonStores.Shared/Auth/Auth.cs:25` — "`public record RefreshResponse`"; consumed at `src/api/ArggonStores.Api/Controllers/AuthController.cs:68` — "`public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)`".
19. VIOLATION (DTO home, Application, additional instances): `src/api/ArggonStores.Application/Stores/StoreDtos.cs:3` — "`public class SelectProductsRequest`"; `src/api/ArggonStores.Application/PlatformAdmin/UpdatePlatformProductRequest.cs:14` — "`public sealed class PlatformProductDto`"; `src/api/ArggonStores.Application/Payments/MercadoPagoGatewayDtos.cs:12` — "`public class MercadoPagoPreferenceRequest`".
20. Lower-severity DTO homes (private/controller-scoped, still outside Shared): `src/api/ArggonStores.Api/Controllers/WebhookEventsAdminController.cs:97` — "`private sealed record FailedWebhookEventResponse(`"; `src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs:582` — "`private sealed class OAuthTokenRequest`"; `src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs:593` — "`private sealed class OAuthTokenResponse`".
21. Not a DTO violation: Domain entities whose names end in `Request` are aggregates, not wire DTOs: `src/api/ArggonStores.Domain/Entities/SubscriptionCancellationRequest.cs:7` — "`public sealed class SubscriptionCancellationRequest : ITenantScoped`".
22. DI surface (Api composition root): Infrastructure registration is a single call from Api: `src/api/ArggonStores.Api/Program.cs:360` — "`builder.Services.AddInfrastructure(`", defined at `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:36` — "`public static IServiceCollection AddInfrastructure(`".
23. DI surface (Infrastructure): `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:65` — "`services.AddDbContext<PosDbContext>(dbOptions =>`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:76` — "`services.AddTenantContext();`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:79` — "`services.AddRepositories();`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:80` — "`services.AddSecurityServices(configuration);`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:81` — "`services.AddEmailSender(configuration);`".
24. DI surface (tenancy + unit of work + EF inspector): `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:96` — "`services.AddScoped<ITenantContext, TenantContext>();`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:209` — "`services.AddScoped<IUnitOfWork, UnitOfWork>();`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:215` — "`services.AddScoped<IDbExceptionInspector, NpgsqlDbExceptionInspector>();`".
25. DI surface (repositories are Infrastructure-scoped registrations): `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:166` — "`services.AddScoped<IProductRepository, ProductRepository>();`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:184` — "`services.AddScoped<ICartRepository, CartRepository>();`"; `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:199` — "`services.AddScoped<IWebhookEventRepository, WebhookEventRepository>();`".
26. DI surface (Application services registered in Api, no `AddApplication` extension exists — search in Validation V8 returned exit 1): `src/api/ArggonStores.Api/Program.cs:557` — "`builder.Services.AddScoped<ICartService, CartService>();`"; `src/api/ArggonStores.Api/Program.cs:559` — "`builder.Services.AddScoped<IOrderService, OrderService>();`"; `src/api/ArggonStores.Api/Program.cs:566` — "`builder.Services.AddScoped<ISaleService, SaleService>();`"; `src/api/ArggonStores.Api/Program.cs:577` — "`builder.Services.AddScoped<IStoreService, StoreService>();`".
27. DI surface (Web): `src/blazor/ArggonStores.Web/Program.cs:60` — "`builder.Services.AddSingleton<ITokenManager, TokenManager>();`"; `src/blazor/ArggonStores.Web/Program.cs:66` — "`builder.Services.AddScoped<IApiClient, ApiClient>();`"; `src/blazor/ArggonStores.Web/Program.cs:67` — "`builder.Services.AddScoped<IStoreAccessState, StoreAccessState>();`".
28. Hosted services are registered almost entirely in Api `Program.cs` behind a jobs flag: `src/api/ArggonStores.Api/Program.cs:459` — "`var jobsEnabled = builder.Configuration.GetValue(\"Jobs:Enabled\", true);`"; `src/api/ArggonStores.Api/Program.cs:467` — "`if (jobsEnabled)`"; inside it `src/api/ArggonStores.Api/Program.cs:493` — "`builder.Services.AddHostedService(sp => new WebhookEventProcessingService(`" and `src/api/ArggonStores.Api/Program.cs:548` — "`builder.Services.AddHostedService<ArggonStores.Api.Services.MercadoPagoOrderReconcileService>();`".
29. Hosted services registered unconditionally (outside the jobs block): `src/api/ArggonStores.Api/Program.cs:171` — "`builder.Services.AddHostedService<PaymentIndexesStartupCheck>();`"; `src/api/ArggonStores.Api/Program.cs:318` — "`builder.Services.AddHostedService<ArggonStores.Api.Options.PlatformMercadoPagoStartupValidator>();`"; `src/api/ArggonStores.Api/Program.cs:460` — "`builder.Services.AddHostedService<ArggonStores.Api.Services.MonotributoIssuerCuitWarningService>();`".
30. Hosted service implementations live in Api `Services/` (plus health-check/options types): `src/api/ArggonStores.Api/Services/WebhookEventProcessingService.cs:8` — "`public class WebhookEventProcessingService : BackgroundService`"; `src/api/ArggonStores.Api/Services/CloudFederationSyncService.cs:7` — "`public sealed class CloudFederationSyncService : BackgroundService`"; `src/api/ArggonStores.Api/Services/RefreshTokenCleanupService.cs:6` — "`public class RefreshTokenCleanupService : BackgroundService`"; `src/api/ArggonStores.Api/HealthChecks/PaymentIndexesHealthCheck.cs:70` — "`public sealed class PaymentIndexesStartupCheck : BackgroundService`"; `src/api/ArggonStores.Api/Options/PlatformMercadoPagoStartupValidator.cs:9` — "`public sealed class PlatformMercadoPagoStartupValidator : IHostedService`".
31. One hosted service is registered from Infrastructure's email extension, an exception to "hosted services in Api": `src/api/ArggonStores.Infrastructure/Emailing/EmailServiceCollectionExtensions.cs:19` — "`services.AddHostedService<EmailProviderOffWarningService>();`"; `src/api/ArggonStores.Infrastructure/Emailing/EmailProviderOffWarningService.cs:10` — "`ILogger<EmailProviderOffWarningService> logger) : IHostedService`".
32. Federation sync hosted service is additionally gated against the Testing environment: `src/api/ArggonStores.Api/Program.cs:585` — "`if (jobsEnabled && !builder.Environment.IsEnvironment(\"Testing\"))`"; `src/api/ArggonStores.Api/Program.cs:587` — "`builder.Services.AddHostedService<ArggonStores.Api.Services.CloudFederationSyncService>();`".
33. Store-isolation contract types live in Domain: `src/api/ArggonStores.Domain/Tenancy/ITenantScoped.cs:3` — "`public interface ITenantScoped`"; `src/api/ArggonStores.Domain/Tenancy/ITenantScoped.cs:5` — "`Guid StoreId { get; }`"; `src/api/ArggonStores.Domain/Tenancy/ITenantContext.cs:11` — "`IDisposable RunAs(Guid storeId, string reason);`"; `src/api/ArggonStores.Domain/Tenancy/ITenantContext.cs:13` — "`IDisposable RunAsPlatform(string reason);`".
34. Store-isolation implementation forbids unreadable or switched store scope: `src/api/ArggonStores.Infrastructure/Tenancy/TenantContext.cs:6` — "`public sealed class TenantContext : ITenantContext`"; `src/api/ArggonStores.Infrastructure/Tenancy/TenantContext.cs:23` — "`StoreId remains unreadable in platform mode`"; `src/api/ArggonStores.Infrastructure/Tenancy/TenantContext.cs:36` — "`Cannot switch ITenantContext from store {current} to {storeId}. Nested RunAs is only allowed for the same store`"; `src/api/ArggonStores.Infrastructure/Tenancy/TenantContext.cs:52` — "`public IDisposable RunAsPlatform(string reason)`".
35. Store-isolation enforcement point (EF query filter): `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:115` — "`private bool TenantFilterBypass => _tenant is null || _tenant.IsPlatform;`"; `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:1524` — "`modelBuilder.Entity<TEntity>().HasQueryFilter(e =>`"; `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:1525` — "`TenantFilterBypass || e.StoreId == TenantFilterStoreId);`". Note `_tenant is null` also bypasses the filter at `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:115`.
36. No `IgnoreQueryFilters` escape hatch found anywhere in `src/` (search in Validation V9 returned exit 1), so the query filter above is not locally disabled in code.
37. Store-isolation enforcement point (HTTP tenant middleware sets scope from JWT claim or storefront subdomain): `src/api/ArggonStores.Api/Middleware/TenantContextMiddleware.cs:34` — "`tenant.RunAs(jwtStoreId, \"jwt-store-id-claim\")`"; `src/api/ArggonStores.Api/Middleware/TenantContextMiddleware.cs:40` — "`tenant.RunAs(storeId, \"jwt-store-id-claim\")`"; `src/api/ArggonStores.Api/Middleware/TenantContextMiddleware.cs:97` — "`tenant.RunAs(store.Id, \"storefront-subdomain\")`".
38. Store-isolation enforcement point (`[RequireStore]` filter compares route/body `storeId` against the claim): `src/api/ArggonStores.Api/Filters/RequireStoreAttribute.cs:10` — "`public class RequireStoreAttribute : ActionFilterAttribute`"; `src/api/ArggonStores.Api/Filters/RequireStoreAttribute.cs:24` — "`var storeId = context.HttpContext.User.GetStoreId();`"; `src/api/ArggonStores.Api/Filters/RequireStoreAttribute.cs:32` — "`&& value is Guid parameterId`"; `src/api/ArggonStores.Api/Filters/RequireStoreAttribute.cs:33` — "`&& parameterId != storeId.Value)`".
39. `[RequireStore]` is class-level on staff controllers including `src/api/ArggonStores.Api/Controllers/ProductsController.cs:16` — "`[RequireStore]`", `src/api/ArggonStores.Api/Controllers/SalesController.cs:22` — "`[RequireStore]`", `src/api/ArggonStores.Api/Controllers/BillingController.cs:17` — "`[RequireStore]`", and `src/api/ArggonStores.Api/Controllers/StoresController.cs:30` — "`[RequireStore]`" with per-action overrides such as `src/api/ArggonStores.Api/Controllers/StoresController.cs:99` — "`[RequireStore(ParameterName = \"id\")]`".
40. Coverage gap (adjacent, not proven exploitable here): `CashController` and `CategoriesController` have no class-level `[RequireStore]` — `src/api/ArggonStores.Api/Controllers/CashController.cs:13` — "`[Route(\"api/cash\")]`" followed by `src/api/ArggonStores.Api/Controllers/CashController.cs:15` — "`public class CashController : ControllerBase`"; `src/api/ArggonStores.Api/Controllers/CategoriesController.cs:12` — "`[Route(\"api/categories\")]`" followed by `src/api/ArggonStores.Api/Controllers/CategoriesController.cs:14` — "`public class CategoriesController : ControllerBase`" — so their isolation rests on the JWT-derived tenant scope (`src/api/ArggonStores.Api/Middleware/TenantContextMiddleware.cs:40`) and the store-scope authorization policy `src/api/ArggonStores.Api/Program.cs:451` — "`.RequireAssertion(ctx => ctx.User.GetStoreId() is not null));`".
41. Store-isolation enforcement point (subscription gate, but bypassed while subscriptions are disabled): `src/api/ArggonStores.Api/Filters/StoreAccessGateFilter.cs:14` — "`public sealed class StoreAccessGateFilter : IAsyncActionFilter`"; `src/api/ArggonStores.Api/Filters/StoreAccessGateFilter.cs:43` — "`if (!_options.SubscriptionsEnabled)`"; `src/api/ArggonStores.Api/Filters/StoreAccessGateFilter.cs:55` — "`var storeId = user.GetStoreId();`".
42. Store-isolation enforcement point (background webhook processing opens a per-event store scope): `src/api/ArggonStores.Api/Services/WebhookEventProcessingService.cs:114` — "`using (webhookEvent.StoreId is Guid eventStoreId`"; `src/api/ArggonStores.Api/Services/WebhookEventProcessingService.cs:115` — "`? tenant.RunAs(eventStoreId, \"webhook-process-event\")`".
43. Store-isolation enforcement point (SignalR hub derives store from the connection user): `src/api/ArggonStores.Api/Hubs/OrdersHub.cs:35` — "`var storeId = Context.User!.GetStoreId();`".
44. ADR coverage: only three ADRs exist in `docs/adr/` (0017, 0018, 0019), each Accepted — `docs/adr/0017-open-source-free-merchant-model.md:3`, `docs/adr/0018-self-hosted-cloud-federation.md:3`, `docs/adr/0019-provider-neutral-compose-deployment.md:3` (all "`- **Status:** Accepted`" as quoted in Sources).
45. ADR coverage gap: ADR-0017/0018 reference ADRs that are not in `docs/adr/`: `docs/adr/0017-open-source-free-merchant-model.md:7` — "`Supersedes:** ADR-0011 and ADR-0012 for **merchant (store) billing**`"; `docs/adr/0017-open-source-free-merchant-model.md:8` — "`Related:** ADR-0010 (catalog ownership & manufacturer/distributor chain), ADR-0014 (product images), ADR-0018`"; `docs/adr/0018-self-hosted-cloud-federation.md:7` — "`Related:** ADR-0010 (shared catalog), ADR-0014 (product images), ADR-0017 (open-source free merchant model).`" (Referenced ADR-0010/0011/0012/0014 files are absent; `docs/adr/` listing is in Validation V10.)
46. ADR-0017 vs code (match): merchant subscriptions stay disabled — `docs/adr/0017-open-source-free-merchant-model.md:7` says "`Billing:SubscriptionsEnabled` remains `false` for merchants" and `src/api/ArggonStores.Api/appsettings.json:29` — "`\"SubscriptionsEnabled\": false,`"; the gate filter bypass at `src/api/ArggonStores.Api/Filters/StoreAccessGateFilter.cs:43` is therefore the live path.
47. ADR-0018 vs code (match): deployment mode is implemented in Infrastructure and exposed by the features endpoint — `src/api/ArggonStores.Infrastructure/Extensions/ConfiguredDeploymentModePolicy.cs:6` — "`public sealed class ConfiguredDeploymentModePolicy : IDeploymentModePolicy`"; `src/api/ArggonStores.Infrastructure/Extensions/ConfiguredDeploymentModePolicy.cs:16` — "`IsMarketplaceEnabled = explicitMarketplace ?? (Mode == DeploymentMode.Cloud);`"; `src/api/ArggonStores.Infrastructure/Extensions/ConfiguredDeploymentModePolicy.cs:19` — "`IsStorefrontEnabled = explicitStorefront ?? true;`"; `src/api/ArggonStores.Api/Controllers/FeaturesConfigController.cs:41` — "`_deploymentModePolicy.IsStorefrontEnabled,`"; registration at `src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs:84` — "`services.AddSingleton<IDeploymentModePolicy, ConfiguredDeploymentModePolicy>();`".
48. ADR-0019 vs code (partial, by its own terms): the Compose stack decision is stated at `docs/adr/0019-provider-neutral-compose-deployment.md:19` — "`The official cloud is the production Compose stack under \`compose/production/\``", while Azure removal is explicitly deferred at `docs/adr/0019-provider-neutral-compose-deployment.md:27` — "`The Azure deployment (... \`infra/\`) is removed once production runs on the stack`", and `infra/` still exists in-tree (see Validation V10); `ARCHITECTURE.md:22` likewise describes both Aspire orchestration and the production Compose stack.
49. `ARCHITECTURE.md` counts vs code (match): "`26 controllers`" at `ARCHITECTURE.md:37` matches the 26 files listed by Validation V11; health endpoints claimed at `ARCHITECTURE.md:72` — "`\`ArggonStores.Api\` maps all three itself in \`Program.cs\` with \`MapHealthChecks\`" match `src/api/ArggonStores.Api/Program.cs:779` — "`app.MapHealthChecks(\"/health/live\"`", `src/api/ArggonStores.Api/Program.cs:785` — "`app.MapHealthChecks(\"/health/ready\"`", `src/api/ArggonStores.Api/Program.cs:791` — "`app.MapHealthChecks(\"/health\"`".

## Hotspots

Line counts are from `wc -l` over `src/` excluding `Migrations/` (Validation V12); method counts are approximate signature counts from the regex script in Validation V13 (marked `~`). Generated EF migration/designer files are excluded from this ranking; the largest generated file is `src/api/ArggonStores.Infrastructure/Migrations/PosDbContextModelSnapshot.cs:4` — "`using Microsoft.EntityFrameworkCore;`" at 4654 lines. Evidence column gives one in-file `path:line` anchor per row.

| Lines | Methods~ | File | Evidence |
|---:|---:|---|---|
| 1658 | 51 | `src/api/ArggonStores.Application/Orders/OrderService.cs` | `src/api/ArggonStores.Application/Orders/OrderService.cs:17` — "`public class OrderService : IOrderService`" |
| 1527 | 2 | `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs` | `src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs:16` — "`public class PosDbContext : DbContext`" |
| 1083 | 27 | `src/api/ArggonStores.Infrastructure/Billing/PlatformMercadoPagoClient.cs` | `src/api/ArggonStores.Infrastructure/Billing/PlatformMercadoPagoClient.cs:16` — "`public sealed class PlatformMercadoPagoClient : IPlatformMercadoPagoClient`" |
| 1027 | 49 | `src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs` | `src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs:12` — "`public class StorefrontCartState : CartStateBase<CartItem>, IStorefrontCartState`" |
| 907 | 47 | `src/api/ArggonStores.Api/Maintenance/DataProtectionKeyRotation.cs` | `src/api/ArggonStores.Api/Maintenance/DataProtectionKeyRotation.cs:30` — "`internal static class DataProtectionKeyRotation`" |
| 894 | 3 | `src/api/ArggonStores.Api/Program.cs` | `src/api/ArggonStores.Api/Program.cs:360` — "`builder.Services.AddInfrastructure(`" |
| 885 | 22 | `src/blazor/ArggonStores.Web/Pages/Orders.razor` | `src/blazor/ArggonStores.Web/Pages/Orders.razor:555` — "`@code {`" |
| 783 | 24 | `src/api/ArggonStores.Application/Auth/CustomerAccountService.cs` | `src/api/ArggonStores.Application/Auth/CustomerAccountService.cs:17` — "`public class CustomerAccountService : ICustomerAccountService`" |
| 751 | 23 | `src/blazor/ArggonStores.Web/Components/ProductFormModal.razor` | `src/blazor/ArggonStores.Web/Components/ProductFormModal.razor:313` — "`@code {`" |
| 743 | 19 | `src/api/ArggonStores.Application/Sales/SaleService.cs` | `src/api/ArggonStores.Application/Sales/SaleService.cs:16` — "`public class SaleService : ISaleService`" |
| 736 | 21 | `src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs` | `src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs:13` — "`public sealed class OperationalPurgeRepository : IOperationalPurgeRepository`" |
| 723 | 12 | `src/api/ArggonStores.Application/Billing/Invoicing/PlatformSubscriptionInvoiceProcessor.cs` | `src/api/ArggonStores.Application/Billing/Invoicing/PlatformSubscriptionInvoiceProcessor.cs:31` — "`public sealed class PlatformSubscriptionInvoiceProcessor : IPlatformSubscriptionInvoiceProcessor`" |
| 668 | 14 | `src/api/ArggonStores.Application/Stores/CashShiftService.cs` | `src/api/ArggonStores.Application/Stores/CashShiftService.cs:9` — "`using Microsoft.EntityFrameworkCore;`" |
| 647 | 9 | `src/api/ArggonStores.Application/Billing/BandEvaluationProcessor.cs` | `src/api/ArggonStores.Application/Billing/BandEvaluationProcessor.cs:5` — "`using Microsoft.EntityFrameworkCore;`" |
| 633 | 18 | `src/api/ArggonStores.Api/Controllers/StorefrontController.cs` | `src/api/ArggonStores.Api/Controllers/StorefrontController.cs:31` — "`public class StorefrontController : ControllerBase`" |
| 606 | 33 | `src/api/ArggonStores.Api/Controllers/StoresController.cs` | `src/api/ArggonStores.Api/Controllers/StoresController.cs:31` — "`public class StoresController : ControllerBase`" |
| 570 | 28 | `src/api/ArggonStores.Domain/Entities/StoreSubscription.cs` | `src/api/ArggonStores.Domain/Entities/StoreSubscription.cs:7` — "`public sealed class StoreSubscription : ITenantScoped`" |

Notable by method count alone (same script, Validation V13): `src/blazor/ArggonStores.Web/Services/QueryKeys.cs:3` — "`public static class QueryKeys`" (107 lines, 27 methods~) and `src/blazor/ArggonStores.Web/Pages/Inventory.razor.cs:11` — "`public partial class Inventory`" (346 lines, 31 methods~).

## Validation log

All commands were run read-only from the repository root `/home/arggondev/.local/share/opencode/worktree/bda0ba/tidy-wolf` before writing this file, except V14 which was run after writing it.

### V1 — Project references

Command: `rg -n "ProjectReference" --glob "*.csproj" .; echo EXIT:$?`

Result (exit 0), product and hosting edges:

```text
./src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:27:    <ProjectReference Include="..\..\shared\ArggonStores.Shared\ArggonStores.Shared.csproj" />
./src/api/ArggonStores.Api/ArggonStores.Api.csproj:28:    <ProjectReference Include="..\ArggonStores.Application\ArggonStores.Application.csproj" />
./src/api/ArggonStores.Api/ArggonStores.Api.csproj:29:    <ProjectReference Include="..\ArggonStores.Infrastructure\ArggonStores.Infrastructure.csproj" />
./src/api/ArggonStores.Api/ArggonStores.Api.csproj:30:    <ProjectReference Include="..\..\..\aspire\ArggonStores.ServiceDefaults\ArggonStores.ServiceDefaults.csproj" />
./src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj:44:    <ProjectReference Include="..\ArggonStores.Application\ArggonStores.Application.csproj" />
./src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj:45:    <ProjectReference Include="..\ArggonStores.Domain\ArggonStores.Domain.csproj" />
./src/api/ArggonStores.Application/ArggonStores.Application.csproj:4:    <ProjectReference Include="..\ArggonStores.Domain\ArggonStores.Domain.csproj" />
./src/api/ArggonStores.Application/ArggonStores.Application.csproj:5:    <ProjectReference Include="..\..\shared\ArggonStores.Shared\ArggonStores.Shared.csproj" />
EXIT:0
```

### V2 — Domain and Shared have no `ProjectReference`

Command: `rg -n "ProjectReference" src/api/ArggonStores.Domain/ArggonStores.Domain.csproj src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj; echo exit:$?`

Result: no matches printed for either file (only the hosting/script/test edges listed in V1 match the repo-wide search); combined with the full-file reads `src/api/ArggonStores.Domain/ArggonStores.Domain.csproj:13` — "`</Project>`" and `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:16` — "`</Project>`", exit 1 for this scoped search.

### V3 — EF package in Application csproj

Command: `rg -n "Microsoft\.EntityFrameworkCore" src/api/ArggonStores.Application/ArggonStores.Application.csproj; echo exit:$?`

Result:

```text
10:    <PackageReference Include="Microsoft.EntityFrameworkCore" />
exit:0
```

### V4 — EF usings in Application (13 files)

Command: `rg -n "Microsoft\.EntityFrameworkCore" src/api/ArggonStores.Application --glob "*.cs"; echo exit:$?`

Result (exit 0):

```text
src/api/ArggonStores.Application/Stores/StoreSettingsService.cs:6:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Stores/CashShiftService.cs:9:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Sales/SaleService.cs:11:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/PlatformAdmin/PlatformCatalogService.cs:4:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Orders/WebhookEventProcessor.cs:6:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Orders/OrderService.cs:11:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Common/IDbExceptionInspector.cs:1:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Categories/CategoryService.cs:7:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Billing/TrialLifecycleGapProcessor.cs:4:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Cart/CartService.cs:9:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Billing/BandEvaluationProcessor.cs:5:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Billing/Constancia/EmailAcuseReconcileTracker.cs:2:using Microsoft.EntityFrameworkCore;
src/api/ArggonStores.Application/Billing/Constancia/EmailConstanciaDelivery.cs:2:using Microsoft.EntityFrameworkCore;
exit:0
```

Count check: `rg -n "Microsoft\.EntityFrameworkCore" src/api/ArggonStores.Application --glob "*.cs" | wc -l` printed `13`.

### V5 — No ArggonStores.Infrastructure namespace in Application/Domain

Command: `rg -n "ArggonStores\.Infrastructure" src/api/ArggonStores.Application src/api/ArggonStores.Domain --glob "*.cs"; echo exit:$?`

Result: no matches in Application/Domain for the ArggonStores namespace; the broader search `rg -n "Infrastructure" src/api/ArggonStores.Application src/api/ArggonStores.Domain --glob "*.cs"` returned only `src/api/ArggonStores.Application/Stores/ReceiptService.cs:16` — "`using QuestPDF.Infrastructure;`" and `src/api/ArggonStores.Application/Billing/Constancia/ConstanciaDocumentPdf.cs:5` — "`using QuestPDF.Infrastructure;`", exit 0 for that broader pattern.

### V6 — No DbContext/EF in Domain

Command: `rg -n "Microsoft\.EntityFrameworkCore|DbContext|ArggonStores\.Infrastructure|ArggonStores\.Application|ArggonStores\.Shared" src/api/ArggonStores.Domain --glob "*.cs"; echo exit:$?`

Result: exit 1, no matches. Command: `rg -n "DbContext|PosDbContext" src/api/ArggonStores.Application src/api/ArggonStores.Domain --glob "*.cs"; echo exit:$?` — Result: exit 1, no matches.

### V7 — No Api/Application/Domain/Infrastructure types in Web

Command: `rg -n "using ArggonStores\.(Api|Infrastructure|Application|Domain)" src/blazor/ArggonStores.Web --glob "*.cs" --glob "*.razor"; echo exit:$?` — Result: exit 1, no matches. Command: `rg -n "ArggonStores\.(Api|Application|Domain|Infrastructure)" src/blazor/ArggonStores.Web --glob "*.cs" --glob "*.razor"; echo exit:$?` — Result: exit 1, no matches.

### V8 — No `AddApplication` extension

Command: `rg -n "AddApplication" src --glob "*.cs"; echo exit:$?` — Result: exit 1, no matches. Application services are registered individually in Api, e.g. `src/api/ArggonStores.Api/Program.cs:559` — "`builder.Services.AddScoped<IOrderService, OrderService>();`".

### V9 — No `IgnoreQueryFilters`

Command: `rg -n "IgnoreQueryFilters" src --glob "*.cs"; echo exit:$?` — Result: exit 1, no matches (run twice, same result).

### V10 — ADR and infra listing

Command: `ls docs/adr/ infra/; echo exit:$?`

Result (exit 0):

```text
docs/adr/:
0017-open-source-free-merchant-model.md
0018-self-hosted-cloud-federation.md
0019-provider-neutral-compose-deployment.md

infra/:
entra
```

Command: `rg -n "Status:|Accepted" docs/adr/*.md` — Result: `docs/adr/0017-open-source-free-merchant-model.md:3`, `docs/adr/0018-self-hosted-cloud-federation.md:3`, `docs/adr/0019-provider-neutral-compose-deployment.md:3`, each "`- **Status:** Accepted`", exit 0.

### V11 — Controller count

Command: `ls src/api/ArggonStores.Api/Controllers/*.cs | wc -l; echo exit:$?` — Result: `26`, exit 0, matching `ARCHITECTURE.md:37` — "`26 controllers`".

### V12 — File lengths (hotspots, non-generated)

Command: `find src -name '*.cs' -o -name '*.razor' | grep -v Migrations | xargs wc -l | sort -rn | head -n 50; echo exit:$?`

Result (exit 0), first rows verbatim:

```text
  93732 total
   1658 src/api/ArggonStores.Application/Orders/OrderService.cs
   1527 src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs
   1083 src/api/ArggonStores.Infrastructure/Billing/PlatformMercadoPagoClient.cs
   1027 src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs
    907 src/api/ArggonStores.Api/Maintenance/DataProtectionKeyRotation.cs
    894 src/api/ArggonStores.Api/Program.cs
    885 src/blazor/ArggonStores.Web/Pages/Orders.razor
    783 src/api/ArggonStores.Application/Auth/CustomerAccountService.cs
    751 src/blazor/ArggonStores.Web/Components/ProductFormModal.razor
    743 src/api/ArggonStores.Application/Sales/SaleService.cs
    736 src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs
    723 src/api/ArggonStores.Application/Billing/Invoicing/PlatformSubscriptionInvoiceProcessor.cs
    722 src/blazor/ArggonStores.Web/Pages/Subscription.razor
    668 src/api/ArggonStores.Application/Stores/CashShiftService.cs
    652 src/blazor/ArggonStores.Web/Pages/SalesHistory.razor
    647 src/api/ArggonStores.Application/Billing/BandEvaluationProcessor.cs
    633 src/api/ArggonStores.Api/Controllers/StorefrontController.cs
    622 src/blazor/ArggonStores.Web/Components/Billing/ReceptorBillingSection.razor
    619 src/api/ArggonStores.Application/Billing/RequestSelfServiceCancel.cs
    615 src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs
    606 src/api/ArggonStores.Api/Controllers/StoresController.cs
exit:0
```

Generated files (for the excluded-from-ranking note): `find src -name '*.cs' -o -name '*.razor' | xargs wc -l | sort -rn | head -n 5` printed `4657 src/api/ArggonStores.Infrastructure/Migrations/20261211130000_AddDataTransferConsents.Designer.cs` and `4654 src/api/ArggonStores.Infrastructure/Migrations/PosDbContextModelSnapshot.cs`, exit 0.

### V13 — Method counts (approximate)

Command: `python3` script over `pathlib.Path('src').rglob('*.cs')` (and `*.razor` in a second pass), counting lines with `t.count(chr(10))+1` and methods with regex `^\s*(public|private|protected|internal)\s+(static\s+)?(async\s+)?[\w<>,\[\]?\s]+\s+\w+\s*\(` (max of the anchored and unanchored variants for `.razor`), skipping any path containing `Migrations`, then sorting by lines and by methods; `echo exit:$?`

Result (exit 0), top rows verbatim:

```text
1659 lines 51 methods~ src/api/ArggonStores.Application/Orders/OrderService.cs
1528 lines 2 methods~ src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs
1084 lines 27 methods~ src/api/ArggonStores.Infrastructure/Billing/PlatformMercadoPagoClient.cs
1028 lines 49 methods~ src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs
908 lines 47 methods~ src/api/ArggonStores.Api/Maintenance/DataProtectionKeyRotation.cs
895 lines 3 methods~ src/api/ArggonStores.Api/Program.cs
886 lines 22 methods~ src/blazor/ArggonStores.Web/Pages/Orders.razor
784 lines 24 methods~ src/api/ArggonStores.Application/Auth/CustomerAccountService.cs
752 lines 23 methods~ src/blazor/ArggonStores.Web/Components/ProductFormModal.razor
744 lines 19 methods~ src/api/ArggonStores.Application/Sales/SaleService.cs
exit:0
```

Off-by-one note: the script counts a final line without newline, so its line numbers are `wc -l` + 1; the Hotspots table uses the `wc -l` values from V12.

### V14 — Post-write checks on this file

Commands (run after writing this file; results are also returned verbatim in the delivery report):

- `rg -c "path:" docs/research/baseline/b2-architecture.md; echo exit:$?`
- `rg -c ":\d+" docs/research/baseline/b2-architecture.md; echo exit:$?`
- `wc -l docs/research/baseline/b2-architecture.md; echo exit:$?`
- `git status --porcelain; echo exit:$?`

Expected: the `path:` count is at least 1 (the citation-format line in Sources and the command lines above contain that literal), the colon-digit count is large (every finding/table row), `wc -l` is the length of this file, and `git status --porcelain` lists only this new file for this task.
