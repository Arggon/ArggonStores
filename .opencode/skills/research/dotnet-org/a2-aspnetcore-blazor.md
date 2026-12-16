# A2 ASP.NET Core and Blazor harvest
Scope: dotnet/aspnetcore, dotnet/razor, and dotnet/AspNetCore.Docs checked against ArggonStores (.NET 11 Clean Architecture, Blazor WebAssembly POS/Manager/Storefront/Marketplace, EF Core with Npgsql, Aspire). Every finding carries source, path, a verbatim quote of at most three lines, why, and applies_to; any finding missing a field was omitted.
## Sources
- repo: dotnet/aspnetcore
  SHA: bb89b39defbb67d060f285a5138cfb7aff413127 (main)
  license: MIT
  what read: sparse checkout of src/Http, src/OpenApi, src/Components, src/HealthChecks, src/SignalR, src/Antiforgery, src/OutputCaching, and src/Middleware/RateLimiting via `git clone --depth 1 --filter=blob:none --sparse`; cited MinimalSample Program.cs and OpenApiServiceCollectionExtensions.cs.
- repo: dotnet/AspNetCore.Docs
  SHA: fcb4b29786ecd07117f66423580ffed35dbd8ccb (main)
  license: CC-BY-4.0
  what read: sparse checkout of aspnetcore/fundamentals, aspnetcore/web-api, aspnetcore/performance, aspnetcore/security, aspnetcore/host-and-deploy, aspnetcore/signalr, and aspnetcore/blazor via `git clone --depth 1 --filter=blob:none --sparse`.
- repo: dotnet/razor
  SHA: 8fcba40eb7566d4efc2765edb5fbd517605f720b (archive, the repository default branch)
  license: no license endpoint returned by `gh api repos/dotnet/razor/license` (404); README only
  what read: `git clone --depth 1 --filter=blob:none --sparse` and README.md on the archive branch.

## Findings
### 1. Prefer TypedResults over Results in Minimal APIs
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/minimal-apis.md
path: aspnetcore/fundamentals/minimal-apis.md
quote:
> Returning `TypedResults` is preferred to returning <xref:Microsoft.AspNetCore.Http.Results>. For more information, see [`TypedResults` versus `Results`](minimal-apis/responses.md#typedresults-versus-results).
why: New or migrated Minimal API endpoints in a future .NET 11 API slice should use TypedResults for compile-time result typing instead of the untyped Results helper.
applies_to: src/api/ArggonStores.Api (future Minimal API endpoints; current controllers unaffected)
### 2. Endpoint groups compose with nested MapGroup calls
source: https://github.com/dotnet/aspnetcore/blob/bb89b39defbb67d060f285a5138cfb7aff413127/src/Http/samples/MinimalSample/Program.cs
path: src/Http/samples/MinimalSample/Program.cs
quote:
> var outer = app.MapGroup("/outer");
> var inner = outer.MapGroup("/inner");
why: Nested MapGroup is the upstream pattern for applying shared conventions, filters, and auth to a versioned API surface such as store-scoped routes.
applies_to: src/api/ArggonStores.Api/Program.cs, src/api/ArggonStores.Api/Controllers (if migrating from controllers to Minimal APIs)
### 3. Endpoint filters run FIFO before next and FILO after next
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/minimal-apis/min-api-filters.md
path: aspnetcore/fundamentals/minimal-apis/min-api-filters.md
quote:
> * The execution order of filter code called _before_ the call to `EndpointFilterDelegate` (`next`) is First In, First Out (FIFO).
> * The execution order of filter code called _after_ the call to `EndpointFilterDelegate` (`next`) is First In, Last Out (FILO).
why: Filter ordering determines whether store-access, validation, and ProblemDetails filters see a request before or after the handler in a Minimal API design.
applies_to: src/api/ArggonStores.Api/Filters, src/api/ArggonStores.Api/Program.cs
### 4. IEndpointFilter instances can use DI but filters themselves are not resolved from DI
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/minimal-apis/min-api-filters.md
path: aspnetcore/fundamentals/minimal-apis/min-api-filters.md
quote:
> Filters that implement the `IEndpointFilter` interface can resolve dependencies from [Dependency Injection (DI)](../dependency-injection.md), as shown in the previous code. Although filters can resolve dependencies from DI, filters themselves **can't** be resolved from DI.
why: A Clean Architecture filter that needs Application-layer services must capture them via constructor/DI inside the filter implementation rather than expecting the filter itself to be DI-resolved.
applies_to: src/api/ArggonStores.Api/Filters/StoreAccessGateFilter.cs
### 5. Microsoft.Extensions.Validation serves both Blazor and Minimal APIs
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/validation.md
path: aspnetcore/fundamentals/validation.md
quote:
> <xref:Microsoft.Extensions.Validation?displayProperty=fullName> provides model validation for Blazor and Minimal API projects.
why: Sharing one validation model between the Blazor WASM forms and any future Minimal API endpoints avoids divergent DataAnnotations rules for POS, Manager, and Storefront.
applies_to: src/blazor/ArggonStores.Web, src/api/ArggonStores.Api, src/shared/ArggonStores.Shared
### 6. AddValidation enables automatic Minimal API parameter validation before the handler
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/validation.md
path: aspnetcore/fundamentals/validation.md
quote:
> builder.Services.AddValidation();
why: Registering validation at startup is the .NET 11 opt-in that rejects invalid Minimal API input before Clean Architecture handlers execute.
applies_to: src/api/ArggonStores.Api/Program.cs (future AddValidation registration)
### 7. AddProblemDetails generates ProblemDetails for empty-body error responses in Minimal APIs
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/error-handling-api.md
path: aspnetcore/fundamentals/error-handling-api.md
quote:
> Minimal API apps can be configured to generate problem details response for all HTTP client and server error responses that ***don't have body content yet*** by using the `AddProblemDetails` extension method.
why: A Minimal API surface should reuse RFC 9457 ProblemDetails instead of inventing a per-endpoint error JSON shape.
applies_to: src/api/ArggonStores.Api/Program.cs, src/api/ArggonStores.Api/Extensions/ErrorHttpMapper.cs
### 8. Built-in OpenAPI is AddOpenApi plus a Development-only MapOpenApi endpoint
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/openapi/overview.md
path: aspnetcore/fundamentals/openapi/overview.md
quote:
> * `AddOpenApi` registers services required for OpenAPI document generation into the application's DI container.
> * `MapOpenApi` adds an endpoint into the application for viewing the OpenAPI document serialized into JSON. The OpenAPI endpoint is restricted to the `Development` environment to minimize the risk of exposing sensitive information and reduce the vulnerabilities in production.
why: The built-in .NET 11 OpenAPI path is the candidate replacement or complement to Swashbuckle for documenting the Aspire-hosted API.
applies_to: src/api/ArggonStores.Api/Program.cs
### 9. Starting in .NET 11 the default generated OpenAPI version is 3.2
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/openapi/aspnetcore-openapi.md
path: aspnetcore/fundamentals/openapi/aspnetcore-openapi.md
quote:
> Starting in .NET 11, the default OpenAPI version for generated documents is 3.2. In .NET 10, the default is 3.1. To change the version, explicitly set the <xref:Microsoft.AspNetCore.OpenApi.OpenApiOptions.OpenApiVersion> property of the <xref:Microsoft.AspNetCore.OpenApi.OpenApiOptions> in the `configureOptions` delegate parameter of <xref:Microsoft.Extensions.DependencyInjection.OpenApiServiceCollectionExtensions.AddOpenApi*>:
why: ArggonStores targets .NET 11, so generated OpenAPI defaults to 3.2 unless OpenApiVersion is explicitly pinned.
applies_to: src/api/ArggonStores.Api/Program.cs
### 10. AddOpenApi adds OpenAPI services for a named document
source: https://github.com/dotnet/aspnetcore/blob/bb89b39defbb67d060f285a5138cfb7aff413127/src/OpenApi/src/Extensions/OpenApiServiceCollectionExtensions.cs
path: src/OpenApi/src/Extensions/OpenApiServiceCollectionExtensions.cs
quote:
>     /// Adds OpenAPI services related to the given document name to the specified <see cref="IServiceCollection"/>.
why: A named document lets the API publish separate internal and public contracts for POS/Manager versus Storefront/Marketplace clients.
applies_to: src/api/ArggonStores.Api/Program.cs
### 11. Fixed-window rate limiting sets PermitLimit per Window with a bounded queue
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/performance/rate-limit.md
path: aspnetcore/performance/rate-limit.md
quote:
> * Calls <xref:Microsoft.AspNetCore.Builder.RateLimiterServiceCollectionExtensions.AddRateLimiter*> to add a rate limiting service to the service collection.
> * Calls `AddFixedWindowLimiter` to create a fixed window limiter with a policy name of `"fixed"` and sets:
> * <xref:System.Threading.RateLimiting.FixedWindowRateLimiterOptions.PermitLimit> to 4 and the time <xref:System.Threading.RateLimiting.FixedWindowRateLimiterOptions.Window> to 12. A maximum of 4 requests per each 12-second window are allowed.
why: Fixed-window policies map directly to login, Mercado Pago webhook, and storefront throttle limits already centralized in the API.
applies_to: src/api/ArggonStores.Api/RateLimiting/RateLimiterPolicyExtensions.cs, src/api/ArggonStores.Api/Program.cs
### 12. AddOutputCache and UseOutputCache only make caching available
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/performance/caching/output.md
path: aspnetcore/performance/caching/output.md
quote:
> Calling the `AddOutputCache`and `UseOutputCache` methods doesn't start caching behavior, it makes caching available. To make the app cache responses, caching must be configured as described in the following sections.
why: Registration alone does not cache Marketplace or catalog responses, so each public endpoint still needs an explicit CacheOutput policy or attribute.
applies_to: src/api/ArggonStores.Api/Program.cs, src/api/ArggonStores.Api/Controllers
### 13. Output cache defaults are 100 MB size, 64 MB body, and 60 seconds
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/performance/caching/output.md
path: aspnetcore/performance/caching/output.md
quote:
> * The <xref:Microsoft.AspNetCore.OutputCaching.OutputCacheOptions.SizeLimit> property sets the maximum size for the cache storage. When the limit is reached, no new responses are cached until older entries are evicted. The default value is 100 MB.
> * The <xref:Microsoft.AspNetCore.OutputCaching.OutputCacheOptions.MaximumBodySize> property sets the maximum size for the response body. If the response body exceeds the limit, it isn't cached. The default value is 64 MB.
> * The <xref:Microsoft.AspNetCore.OutputCaching.OutputCacheOptions.DefaultExpirationTimeSpan> property sets the maximum duration a response is cached, when a time isn't specified in a policy. The default value is 60 seconds.
why: These defaults bound memory for the public-read catalog cache before Aspire/Npgsql-backed responses are cached in process.
applies_to: src/api/ArggonStores.Api/Program.cs (AddOutputCache PublicRead policy)
### 14. Antiforgery middleware for Minimal APIs requires AddAntiforgery plus UseAntiforgery
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/security/anti-request-forgery.md
path: aspnetcore/security/anti-request-forgery.md
quote:
> Call [AddAntiforgery](/dotnet/api/microsoft.extensions.dependencyinjection.antiforgeryservicecollectionextensions.addantiforgery) to register antiforgery services in DI, and <xref:Microsoft.AspNetCore.Builder.AntiforgeryApplicationBuilderExtensions.UseAntiforgery*> to add the Antiforgery Middleware to the request processing pipeline.  Antiforgery tokens are used to mitigate [cross-site request forgery attacks](anti-request-forgery.md).
why: Any future cookie-authenticated Minimal API form endpoint in Manager/Storefront must pair registration with middleware, unlike the JWT-bearer controller API.
applies_to: src/api/ArggonStores.Api/Program.cs
### 15. Antiforgery tokens are only validated when endpoint metadata requires validation
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/security/anti-request-forgery.md
path: aspnetcore/security/anti-request-forgery.md
quote:
> The antiforgery token is only validated if:
>
> * The endpoint contains metadata implementing <xref:Microsoft.AspNetCore.Antiforgery.IAntiforgeryMetadata> where `RequiresValidation=true`.
why: Bearer-token POS and Marketplace APIs should not be assumed antiforgery-protected unless their endpoint metadata opts in.
applies_to: src/api/ArggonStores.Api/Controllers, src/api/ArggonStores.Api/Program.cs
### 16. DisableAntiforgery is only for non-browser or non-cookie endpoints
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/security/anti-request-forgery.md
path: aspnetcore/security/anti-request-forgery.md
quote:
> > * Endpoints that are not callable from a browser (for example, internal APIs)
> > * Endpoints secured with non-cookie-based authentication (for example, bearer tokens or API keys)
why: This bounds when DisableAntiforgery is safe for internal Aspire health or webhook endpoints versus browser cookie flows.
applies_to: src/api/ArggonStores.Api/Controllers/AccountController.cs, repo-wide
### 17. A fallback authorization policy is secure-by-default for endpoints without metadata
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/security/authorization/policies.md
path: aspnetcore/security/authorization/policies.md
quote:
> For a server-side app where most or all endpoints require authentication, set a fallback policy that requires an authenticated user. This secure-by-default approach protects newly added endpoints that don't specify authorization metadata.
why: A fallback policy would protect newly added server endpoints by default while public Storefront and Marketplace reads need explicit anonymous metadata.
applies_to: src/api/ArggonStores.Api/Program.cs (AddAuthorization), src/api/ArggonStores.Api/Controllers
### 18. Readiness and liveness health probes answer different questions
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/host-and-deploy/health-checks.md
path: aspnetcore/host-and-deploy/health-checks.md
quote:
> * *Readiness* indicates if the app is running normally but isn't ready to receive requests.
> * *Liveness* indicates if an app has crashed and must be restarted.
why: Separating PostgreSQL/Npgsql readiness from process liveness prevents Aspire and container restarts on transient database unavailability.
applies_to: src/api/ArggonStores.Api/Program.cs (MapHealthChecks /health/live and /health/ready), src/api/ArggonStores.Api/HealthChecks
### 19. MapHealthChecks registers an endpoint matched with other endpoints
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/host-and-deploy/health-checks.md
path: aspnetcore/host-and-deploy/health-checks.md
quote:
> * <xref:Microsoft.AspNetCore.Builder.HealthCheckApplicationBuilderExtensions.UseHealthChecks*> registers middleware for handling health checks requests in the middleware pipeline.
> * <xref:Microsoft.AspNetCore.Builder.HealthCheckEndpointRouteBuilderExtensions.MapHealthChecks*> registers a health checks endpoint. The endpoint is matched and executed along with other endpoints in the app.
why: Using endpoint-mapped health checks keeps /health routes subject to the same endpoint-aware middleware and routing as the rest of the API.
applies_to: src/api/ArggonStores.Api/Program.cs
### 20. SignalR automatically chooses WebSockets as the preferred transport
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/signalr/introduction.md
path: aspnetcore/signalr/introduction.md
quote:
> SignalR automatically chooses the best transport method within the capabilities of the server and client. WebSockets is the preferred transport because it generally provides the best performance.
why: The OrdersHub push channel for POS pending orders should rely on WebSockets first without forcing a single transport in the Blazor client.
applies_to: src/api/ArggonStores.Api/Hubs, src/blazor/ArggonStores.Web/Services (OrdersHubClient)
### 21. Standalone Blazor WebAssembly has no render-mode concept
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/render-modes.md
path: aspnetcore/blazor/components/render-modes.md
quote:
> This guidance doesn't apply to standalone Blazor WebAssembly apps. Blazor WebAssembly apps only render on the client via a client-side WebAssembly-based runtime and have no concept of a *render mode*. If a render mode is applied to a component in a Blazor WebAssembly app, the render mode designation has no influence on rendering the component. 
why: ArggonStores.Web is standalone WebAssembly, so @rendermode directives and server prerendering guidance do not change its client rendering.
applies_to: src/blazor/ArggonStores.Web/Program.cs, src/blazor/ArggonStores.Web/App.razor
### 22. OnAfterRender does not run during prerendering
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/prerender.md
path: aspnetcore/blazor/components/prerender.md
quote:
> [`OnAfterRender{Async}` component lifecycle events](lifecycle.md#after-component-render-onafterrenderasync) aren't called when prerendering, only after the component renders interactively.
why: Any future Blazor Web App prerendered page must not put JS interop or DOM work in OnAfterRender expecting it to run on the server.
applies_to: src/blazor/ArggonStores.Web (applies only if prerendering is ever adopted)
### 23. OnInitializedAsync must leave the component renderable while awaiting
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/lifecycle.md
path: aspnetcore/blazor/components/lifecycle.md
quote:
> A component must ensure that it's in a valid state for rendering when <xref:Microsoft.AspNetCore.Components.ComponentBase.OnInitializedAsync*> awaits a potentially incomplete <xref:System.Threading.Tasks.Task>. If the method returns an incomplete <xref:System.Threading.Tasks.Task>, the part of the method that completes synchronously must leave the component in a valid state for rendering. For more information, see the introductory remarks of [ASP.NET Core Blazor synchronization context](synchronization-context.md) and [ASP.NET Core Razor component disposal](component-disposal.md).
why: POS and inventory components that await API calls in OnInitializedAsync must render a loading state before the first incomplete task completes.
applies_to: src/blazor/ArggonStores.Web/Components, src/blazor/ArggonStores.Web/Pages
### 24. JS interop calls are asynchronous regardless of the called code
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/javascript-interoperability/index.md
path: aspnetcore/blazor/javascript-interoperability/index.md
quote:
> JS interop calls are asynchronous, regardless of whether the called code is synchronous or asynchronous. Calls are asynchronous to ensure that components are compatible across server-side and client-side rendering models. When adopting server-side rendering, JS interop calls must be asynchronous because they're sent over a network connection. For apps that exclusively adopt client-side rendering, synchronous JS interop calls are supported.
why: Barcode scanning, receipt printing, and Mercado Pago brick interop in the WASM client must be awaited as async calls.
applies_to: src/blazor/ArggonStores.Web/Services/BarcodeScanService.cs, src/blazor/ArggonStores.Web/Services/ReceiptPrintService.cs, src/blazor/ArggonStores.Web/Components/MercadoPagoPaymentBrick.razor.cs
### 25. Virtualize requires identical-height items in a single vertical stack
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/virtualization.md
path: aspnetcore/blazor/components/virtualization.md
quote:
> * **All rendered content items, including [placeholder content](#placeholder), are of identical height.** This makes it possible to calculate which content corresponds to a given scroll position without first fetching every data item and rendering the data into a DOM element.
why: Product and sales-history lists can use Virtualize only if rows are fixed-height, otherwise the POS catalog needs paging instead.
applies_to: src/blazor/ArggonStores.Web/Components/ProductSearch.razor, src/blazor/ArggonStores.Web/Pages/SalesHistory.razor
### 26. ValidationSummary does not announce errors to screen readers by default
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/forms/validation.md
path: aspnetcore/blazor/forms/validation.md
quote:
> In interactive forms, `ValidationSummary` doesn't announce newly displayed errors to screen readers by default. To announce errors without moving focus, place the component inside a `div` with `role="alert"` within the `EditForm`:
why: Manager and Storefront forms need a role=alert live region so validation errors are announced without moving focus.
applies_to: src/blazor/ArggonStores.Web/Components, src/blazor/ArggonStores.Web/Pages
### 27. IL trimming reduces Blazor WebAssembly app size by removing unused code
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/performance/app-download-size.md
path: aspnetcore/blazor/performance/app-download-size.md
quote:
> Trimming unused assemblies from a Blazor WebAssembly app reduces the app's size by removing unused code in the app's binaries. For more information, see [Configure the Trimmer for ASP.NET Core Blazor](../host-and-deploy/configure-trimmer.md).
why: Trimming is a lever for POS/Storefront first-load size on low-end store hardware and phones.
applies_to: src/blazor/ArggonStores.Web (project file and publish profile)
### 28. High-level component events can cause expensive subtree rerendering
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/performance/rendering.md
path: aspnetcore/blazor/performance/rendering.md
quote:
> The last two steps of the preceding sequence continue recursively down the component hierarchy. In many cases, the entire subtree is rerendered. Events targeting high-level components can cause expensive rerendering because every component below the high-level component must rerender.
why: POS screens with high-level event handlers should pass immutable parameters or override ShouldRender to avoid rerendering the whole cart subtree.
applies_to: src/blazor/ArggonStores.Web/Components/Cart.razor, src/blazor/ArggonStores.Web/Layouts
### 29. Blazor WebAssembly authorization must always be checked on the server
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/security/webassembly/index.md
path: aspnetcore/blazor/security/webassembly/index.md
quote:
> **Always perform authorization checks on the server within any API endpoints accessed by your client-side app.**
why: Client-side route guards in the WASM POS/Manager are UX only, so every API endpoint must re-check store scope on the server.
applies_to: src/blazor/ArggonStores.Web/App.razor, src/api/ArggonStores.Api/Controllers, src/api/ArggonStores.Api/Filters/StoreAccessGateFilter.cs
### 30. A client-side Blazor CSP script-src needs wasm-unsafe-eval
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/security/content-security-policy.md
path: aspnetcore/blazor/security/content-security-policy.md
quote:
>     * Specify [`wasm-unsafe-eval`](https://developer.mozilla.org/docs/Web/HTTP/Headers/Content-Security-Policy/script-src#unsafe_webassembly_execution) to permit the client-side Blazor Mono runtime to function.
why: Storefront and POS pages served with a CSP will fail to boot the Mono runtime unless wasm-unsafe-eval is present in script-src.
applies_to: src/blazor/ArggonStores.Web/wwwroot/index.html, repo-wide (hosting headers)
### 31. Razor compiler and tooling has moved from dotnet/razor to dotnet/roslyn
source: https://github.com/dotnet/razor/blob/8fcba40eb7566d4efc2765edb5fbd517605f720b/README.md
path: README.md
quote:
> ## Archived Repository
>
> Razor compiler and tooling has moved into the [dotnet/roslyn](https://github.com/dotnet/roslyn) repository for further development.
why: New .razor compiler behavior for .NET 11 must be harvested from dotnet/roslyn or dotnet/aspnetcore, not the archived dotnet/razor repository.
applies_to: repo-wide
### 32. ErrorBoundary renders child content or error UI on unhandled exceptions
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/fundamentals/handle-errors.md
path: aspnetcore/blazor/fundamentals/handle-errors.md
quote:
> * Renders its child content when an error hasn't occurred.
> * Renders error UI when an unhandled exception is thrown by any component within the error boundary.
why: Narrow ErrorBoundary scopes around POS widgets prevent one broken component from blanking the whole cashier screen.
applies_to: src/blazor/ArggonStores.Web/App.razor, src/blazor/ArggonStores.Web/Layouts, src/blazor/ArggonStores.Web/Components/ErrorHandling
### 33. WebAssembly state persistence across sessions is not automatic
source: https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/state-management/webassembly.md
path: aspnetcore/blazor/state-management/webassembly.md
quote:
> To preserve state across browser sessions, the app must persist the data to some other storage location than the browser's memory. State persistence isn't automatic. You must take steps when developing the app to implement stateful data persistence.
why: Cart and shift state that must survive a browser restart in POS needs explicit ProtectedLocalStorage or localStorage persistence.
applies_to: src/blazor/ArggonStores.Web/Services/LocalStorage.cs, src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs, src/blazor/ArggonStores.Web/Program.cs

## Conflicts and non-applicable
- CONFLICT OpenAPI: built-in docs say `AddOpenApi` registers document services and `MapOpenApi` adds a Development-only JSON endpoint (finding 8, path aspnetcore/fundamentals/openapi/overview.md), but ArggonStores.Api/Program.cs instead registers Swashbuckle via AddSwaggerGen (line 202) and UseSwagger/UseSwaggerUI in Development (lines 775-776); both are recorded.
- CONFLICT ProblemDetails: docs say Minimal APIs use AddProblemDetails to generate problem-details responses (finding 7, path aspnetcore/fundamentals/error-handling-api.md), but ArggonStores.Api/Program.cs UseExceptionHandler (line 733) writes a custom JSON body with error, statusCode, and traceId rather than RFC 9457 ProblemDetails; both are recorded.
- CONFLICT OutputCache ordering: docs state UseOutputCache must be called after UseAuthentication and UseAuthorization in authenticated apps or it can serve content cached for unauthorized users (aspnetcore/performance/caching/output.md line 36 at the pinned Docs SHA), but src/api/ArggonStores.Api/Program.cs calls app.UseOutputCache() at line 763 before app.UseAuthentication() at line 766 and app.UseAuthorization() at line 769; the current PublicRead policy is Origin-varied only, so both statements are recorded.
- CONFLICT dotnet/razor liveness: the scope names dotnet/razor as a source repo, but its pinned README says the Razor compiler moved to dotnet/roslyn (finding 31, path README.md); treat dotnet/razor as non-applicable for new .NET 11 compiler behavior.
- CONFLICT fallback policy: docs recommend a fallback policy that requires an authenticated user for server-side apps (finding 17), but `grep -rn FallbackPolicy src --include='*.cs'` returns no matches in ArggonStores; authorization is instead a DefaultPolicy plus named Customer and store-scope policies in src/api/ArggonStores.Api/Program.cs (line 443).
- NON-APPLICABLE prerendering/render modes: findings 21 and 22 describe standalone WebAssembly and server prerendering; ArggonStores.Web uses WebAssemblyHostBuilder.CreateDefault in src/blazor/ArggonStores.Web/Program.cs with no @rendermode usage found by `grep -rn rendermode src/blazor --include='*.razor'`, so server prerendering guidance does not apply until a Blazor Web App migration.
- NON-APPLICABLE Minimal API filters/groups/validation registration: findings 1-6 describe Minimal API conventions, but the API currently exposes controllers via app.MapControllers() in src/api/ArggonStores.Api/Program.cs (line 814) and no MapGroup, CacheOutput, or AddValidation call exists in src; these findings apply only to a future Minimal API migration or new endpoints.

## Validation log
- `gh auth status` — exit 0, logged in to github.com as Arggon (see report).
- `gh api repos/dotnet/aspnetcore/commits/main --jq .sha` (via default-branch lookup) — exit 0, bb89b39defbb67d060f285a5138cfb7aff413127.
- `gh api repos/dotnet/AspNetCore.Docs/commits/main --jq .sha` (via default-branch lookup) — exit 0, fcb4b29786ecd07117f66423580ffed35dbd8ccb.
- `gh api repos/dotnet/razor/commits/archive --jq .sha` (via default-branch lookup) — exit 0, 8fcba40eb7566d4efc2765edb5fbd517605f720b.
- sparse clones to /tmp/opencode/dotnet-research/a2/{docs,aspnetcore,razor} with `--depth 1 --filter=blob:none --sparse` — exit 0; HEAD verified with `git rev-parse HEAD` in each clone.
- quotes extracted programmatically by line range from the sparse checkouts and asserted to be 1-3 lines — exit 0.
- `rg -c "^source:" docs/research/dotnet-org/a2-aspnetcore-blazor.md; echo exit:$?` — run after writing; output recorded verbatim in the worker report.
- `wc -l docs/research/dotnet-org/a2-aspnetcore-blazor.md` — run after writing; output recorded verbatim in the worker report.
- `git -C /home/arggondev/.local/share/opencode/worktree/bda0ba/tidy-wolf status --porcelain` — run after writing; output recorded verbatim in the worker report.
