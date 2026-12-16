# B4 Frontend and Tests Baseline

## Sources

- path:src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:1 "<Project Sdk=\"Microsoft.NET.Sdk.BlazorWebAssembly\">"
- path:src/blazor/ArggonStores.Web/Program.cs:12 "var builder = WebAssemblyHostBuilder.CreateDefault(args);"
- path:src/blazor/ArggonStores.Web/App.razor:1 "﻿<Router AppAssembly=\"@typeof(App).Assembly\">"
- path:src/blazor/ArggonStores.Web/package.json:6 "\"build:css\": \"npx @tailwindcss/cli -i ./Styles/app.css -o ./wwwroot/css/app.css --minify --content './**/*.razor' --content './**/*.html'\""
- path:Directory.Packages.props:14 "<PackageVersion Include=\"bunit\" Version=\"2.15.2\" />"
- path:tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj:22 "<PackageReference Include=\"Testcontainers.PostgreSql\" />"
- path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:17 "<PackageReference Include=\"bunit\" />"
- path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:15 "<PackageReference Include=\"Microsoft.Playwright\" />"
- path:coverlet.runsettings:8 "<Include>[ArggonStores.Domain]*,[ArggonStores.Application]*</Include>"
- path:concurrent-local.runsettings:7 "<TestSessionTimeout>600000</TestSessionTimeout>"

## Findings

### Headline gaps

- path:src/blazor/ArggonStores.Web/Pages/Orders.razor:555 "@code {" — largest razor file is 885 lines and carries its code block in the same file, so page markup, loading and error state are not split for review or unit reuse.
- path:src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs:1 "using System.Text.Json;" — largest single web file is 1027 lines by `wc -l` (see Validation log), concentrated cart sync state with no split visible at the file head.
- path:coverlet.runsettings:8 "<Include>[ArggonStores.Domain]*,[ArggonStores.Application]*</Include>" — coverage gate covers only Domain and Application, so Blazor Web code under `ArggonStores.Web.Tests` is not gated by line coverage (details under Tests).
- path:tests/ArggonStores.Web.Tests/Usings.cs:3 "global using Bunit;" — bUnit is the frontend test harness, but most JS interop in component tests runs in Loose mode (73 Loose lines vs 14 Strict lines in Validation log), so JS call contracts are largely unverified.
- path:src/blazor/ArggonStores.Web/Pages/CashShifts.razor:19 "<label class=\"text-sm text-on-surface-variant\">Desde:</label>" — some labels have no `for` and do not wrap their input, unlike correctly linked labels elsewhere (details under Accessibility).
- path:src/blazor/ArggonStores.Web/package.json:6 "\"build:css\": \"npx @tailwindcss/cli -i ./Styles/app.css -o ./wwwroot/css/app.css --minify --content './**/*.razor' --content './**/*.html'\"" — Tailwind CSS is a manual npm build, not an MSBuild target in the web csproj, so a plain `dotnet build` does not rebuild CSS (details under Tailwind).

### Render mode and host

- path:src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:1 "<Project Sdk=\"Microsoft.NET.Sdk.BlazorWebAssembly\">" — the web project is Blazor WebAssembly only; no server prerender or auto mode SDK is used.
- path:src/blazor/ArggonStores.Web/Program.cs:12 "var builder = WebAssemblyHostBuilder.CreateDefault(args);" — host is the WebAssembly host builder, not a Blazor United `AddRazorComponents` host.
- path:src/blazor/ArggonStores.Web/Program.cs:13 "builder.RootComponents.Add<App>(\"#app\");" — single root component mounted at `#app`; there is no per-page render-mode selection surface.
- path:src/blazor/ArggonStores.Web/Program.cs:14 "builder.RootComponents.Add<HeadOutlet>(\"head::after\");" — `HeadOutlet` is registered, so page titles and head content flow from components.
- path:src/blazor/ArggonStores.Web/App.razor:4 "<RouteView RouteData=\"@routeData\" DefaultLayout=\"@typeof(PosLayout)\" />" — default layout is `PosLayout`, so manager and public pages must opt into their layouts explicitly.
- path:src/blazor/ArggonStores.Web/wwwroot/index.html:58 "<script src=\"_framework/blazor.webassembly.js\"></script>" — boot is the static WebAssembly script tag in `index.html`.
- path:src/blazor/ArggonStores.Web/wwwroot/index.html:32 "<link rel=\"stylesheet\" href=\"css/app.css?v=20261016b\" />" — stylesheet is a version-queried static file, not bundled through the .NET build.
- Render-mode absence: `rg -n 'RenderMode|InteractiveServer|InteractiveWebAssembly|InteractiveAuto|@rendermode'` over `src/blazor` and `tests` returned no lines (see Validation log); path:src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:1 "<Project Sdk=\"Microsoft.NET.Sdk.BlazorWebAssembly\">" is the positive evidence for WASM-only.

### State containers and services

- path:src/blazor/ArggonStores.Web/Program.cs:64 "builder.Services.AddSingleton<IAuthState, AuthState>();" — auth state is a singleton service, not a cascading value or Fluxor store.
- path:src/blazor/ArggonStores.Web/Program.cs:82 "builder.Services.AddScoped<ICartState, PosCartState>();" — POS cart state is scoped, matching the WASM single-circuit lifetime in practice.
- path:src/blazor/ArggonStores.Web/Program.cs:90 "builder.Services.AddScoped<IStorefrontCartState, StorefrontCartState>();" — storefront cart is a separate scoped state service from POS cart, so two cart models coexist.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/ICartState.cs:11 "event Action? OnChange;" — cart notify contract is a plain `Action` event that components must subscribe to and detach from manually.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/IStorefrontCartState.cs:14 "event Action? OnChange;" — storefront cart repeats the same manual `OnChange` event pattern.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/IStorefrontCartState.cs:15 "event Action? OnPendingUndoChanged;" — storefront cart adds a second notify event for pending undo, so subscribers have two channels to manage.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/IAuthState.cs:13 "event Action? OnChange;" — auth state uses the same event pattern, consistent across the three main state services.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/IAuthState.cs:14 "event Action? OnRefreshNeeded;" — auth adds a refresh-needed event, a second manual subscription surface.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/ICustomerSessionState.cs:13 "event Action? OnChange;" — customer session state repeats the `OnChange` event contract a fourth time.
- path:src/blazor/ArggonStores.Web/Services/CartStateBase.cs:6 "public abstract class CartStateBase<TItem> : IAsyncDisposable, IDisposable" — POS and storefront carts share persistence and debounce through a generic base class.
- path:src/blazor/ArggonStores.Web/Services/CartStateBase.cs:12 "internal const double DebounceDelayMilliseconds = 500;" — cart persistence is debounced at 500 ms in the shared base.
- path:src/blazor/ArggonStores.Web/Services/Abstractions/IQueryCacheService.cs:5 "Task<QueryResult<T>> GetOrFetchAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default);" — query caching is a-service-level key cache, separate from cart and auth state.
- path:src/blazor/ArggonStores.Web/Program.cs:71 "builder.Services.AddSingleton<IQueryCacheService, QueryCacheService>();" — the query cache is a singleton, so cached query results outlive scoped service instances.
- path:src/blazor/ArggonStores.Web/Layouts/PosLayout.razor:80 "<CascadingValue Name=\"PosOverlayOutlet\" Value=\"true\" IsFixed=\"true\">" — cascading values are used only for narrow layout flags, not as the global state mechanism.
- path:src/blazor/ArggonStores.Web/Layouts/PosLayout.razor:115 "<CascadingValue Name=\"PosDrawerOpen\" Value=\"mobileSidebarOpen\">" — the second cascading value carries drawer-open layout state only.
- State-pattern absence: `rg -n 'Fluxor|Redux|MudBlazor|Radzen'` over `src/blazor`, `Directory.Packages.props` and the web csproj returned no lines (see Validation log); path:src/blazor/ArggonStores.Web/Program.cs:64 "builder.Services.AddSingleton<IAuthState, AuthState>();" shows the hand-rolled service alternative.
- path:src/blazor/ArggonStores.Web/Program.cs:56 "builder.Services.AddSingleton(jsonOptions);" — a shared `JsonSerializerOptions` singleton is registered for HTTP clients.
- path:src/blazor/ArggonStores.Web/Program.cs:66 "builder.Services.AddScoped<IApiClient, ApiClient>();" — most API access goes through scoped service wrappers registered one by one in `Program.cs` (50 abstraction files and 69 service files by count in Validation log).

### JS interop surface

- path:src/blazor/ArggonStores.Web/_Imports.razor:8 "@using Microsoft.JSInterop" — JS interop namespace is globally imported for every component.
- path:src/blazor/ArggonStores.Web/Helpers/InputSelectInterop.cs:6 "public static class InputSelectInterop" — the only file named for interop is a small extension helper, not a central interop facade.
- path:src/blazor/ArggonStores.Web/Helpers/InputSelectInterop.cs:12 "var module = await jsRuntime.InvokeAsync<IJSObjectReference>(\"import\", ModulePath);" — the helper lazily imports `./js/inputSelect.js` as a JS module on each call path it serves.
- path:src/blazor/ArggonStores.Web/Services/LocalStorage.cs:16 "private async Task<IJSObjectReference> GetModuleAsync()" — storage interop wraps the JS module behind a service method, with its own lazy module field.
- path:src/blazor/ArggonStores.Web/Services/LocalStorage.cs:24 "_module = await _jsRuntime.InvokeAsync<IJSObjectReference>(\"import\", \"./js/storage.js\");" — each service repeats the lazy `import` pattern against its own JS file.
- path:src/blazor/ArggonStores.Web/Services/BroadcastChannelService.cs:22 "_module = await _jsRuntime.InvokeAsync<IJSObjectReference>(\"import\", \"./js/broadcastChannel.js\");" — broadcast channel repeats the same per-service module import.
- path:src/blazor/ArggonStores.Web/Services/KeyboardShortcutService.cs:54 "_module ??= await _js.InvokeAsync<IJSObjectReference>(\"import\", \"./js/keyboard.js\");" — keyboard shortcuts repeat the pattern with a null-coalescing assignment variant.
- path:src/blazor/ArggonStores.Web/Services/BarcodeScanService.cs:36 "_module = await _js.InvokeAsync<IJSObjectReference>(\"import\", ct, \"./js/barcode.js\");" — barcode scanning is also a JS module import service, not a component-local call site.
- path:src/blazor/ArggonStores.Web/Services/ReceiptPrintService.cs:27 "_module = await _js.InvokeAsync<IJSObjectReference>(\"import\", \"./js/receipt-print.js\");" — receipt printing follows the same service-owned module pattern.
- path:src/blazor/ArggonStores.Web/Services/WebLocksService.cs:137 "_module = await _jsRuntime.InvokeAsync<IJSObjectReference>(\"import\", ModulePath);" — cross-tab locking is another JS module service with its own `GetModuleAsync`.
- path:src/blazor/ArggonStores.Web/Services/SessionHint.cs:41 "_module ??= await _jsRuntime.InvokeAsync<IJSObjectReference>(\"import\", \"./js/sessionHint.js\");" — session hint storage is yet another instance of the duplicated module-lazy-load shape.
- path:src/blazor/ArggonStores.Web/Components/UI/ModalDialog.razor:23 "[Inject] private IJSRuntime JS { get; set; } = default!;" — many components also inject `IJSRuntime` directly (18 `@inject IJSRuntime` lines by count), bypassing the service wrappers.
- path:src/blazor/ArggonStores.Web/Components/UI/Toast.razor:3 "@inject IJSRuntime JS" — the Toast component injects `IJSRuntime` directly and carries 16 `Invoke*Async` mentions, the highest per-file count (see Validation log).
- path:src/blazor/ArggonStores.Web/wwwroot/js/toast.js:1 "function intersects(a, b) {" — JS files live under `wwwroot/js` (20 files, 1267 lines by `wc -l`), largest being toast and receipt-print.
- JS file inventory by `wc -l`: `toast.js` 289 lines, `receipt-print.js` 283, `barcode.js` 123, `modalDialog.js` 120, `mercadopago.js` 117; path:src/blazor/ArggonStores.Web/wwwroot/js/modalDialog.js:20 "if (target instanceof HTMLElement && !target.closest('[role=\"dialog\"]')) {" shows dialog outside-click logic lives in JS.
- path:src/blazor/ArggonStores.Web/wwwroot/index.html:62 "<script src=\"js/receipt-print.js\" type=\"module\"></script>" — some JS is loaded as static module scripts in `index.html` in addition to dynamic imports.
- path:src/blazor/ArggonStores.Web/wwwroot/index.html:64 "<script src=\"js/modalDialog.js\" type=\"module\"></script>" — modal behaviour script is statically loaded, while `ModalDialog` also uses interop from C#.
- Interop scale by count: 36 files mention `IJSRuntime` and 226 mentions of `Invoke(Void)?Async` exist under `src/blazor` (see Validation log); path:src/blazor/ArggonStores.Web/Services/LocalStorage.cs:34 "return await module.InvokeAsync<string?>(\"getItem\", key);" is one service-mediated call among many direct component calls.

### HttpClient usage

- path:src/blazor/ArggonStores.Web/Program.cs:58 "builder.Services.AddSingleton(_ => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });" — there is one DI-created `HttpClient` singleton pointed at the API base URL; no factory pattern is used.
- path:src/blazor/ArggonStores.Web/Program.cs:16 "var bootstrapHttpClient = new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) };" — bootstrap config loading creates a second, ad-hoc `HttpClient` before DI exists.
- path:src/blazor/ArggonStores.Web/Program.cs:43 "var featuresBytes = await bootstrapHttpClient.GetByteArrayAsync($\"{apiBaseUrl.TrimEnd('/')}/api/config/features\");" — the feature-flag bootstrap call also uses the ad-hoc client directly.
- path:src/blazor/ArggonStores.Web/Services/ApiClient.cs:15 "public class ApiClient(" — merchant API traffic is centralised in `ApiClient`, constructed with an injected `HttpClient`.
- path:src/blazor/ArggonStores.Web/Services/ApiClient.cs:16 "HttpClient http," — `ApiClient` receives the singleton `HttpClient` as a primary-constructor parameter.
- path:src/blazor/ArggonStores.Web/Services/ApiClient.cs:27 "public async Task<T> GetAsync<T>(string endpoint, CancellationToken ct = default)" — authenticated GET goes through `ApiClient` helpers rather than components calling `HttpClient` directly.
- path:src/blazor/ArggonStores.Web/Services/ApiClient.cs:64 "var response = await http.PostAsJsonAsync(endpoint, body, jsonOptions, ct);" — POST serialisation uses the shared JSON options singleton.
- path:src/blazor/ArggonStores.Web/Services/CustomerHttpService.cs:18 "public abstract class CustomerHttpService(" — customer and account traffic uses a second, separate HTTP base class instead of `ApiClient`.
- path:src/blazor/ArggonStores.Web/Services/CustomerHttpService.cs:23 "protected HttpClient HttpClient { get; } = httpClient;" — the customer base class exposes the same singleton `HttpClient` to subclasses.
- path:src/blazor/ArggonStores.Web/Services/CustomerHttpService.cs:93 "return await HttpClient.SendAsync(request, ct);" — customer services share CSRF and token handling in this base class.
- HttpClient absence: `rg -n 'IHttpClientFactory|AddHttpClient'` returned no registration lines (see Validation log); path:src/blazor/ArggonStores.Web/Program.cs:58 "builder.Services.AddSingleton(_ => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });" is the replacement pattern actually present.
- HttpClient scale by count: only 7 files under `src/blazor` mention `HttpClient` (16 mentions), so components do not call HTTP directly (see Validation log); path:src/blazor/ArggonStores.Web/Services/TokenManager.cs:15 "private readonly HttpClient _httpClient;" is one of the few direct holders outside the two base paths.

### Component size and duplication

- path:src/blazor/ArggonStores.Web/Pages/Orders.razor:1 "@page \"/inventory/orders\"" — `Orders.razor` is the largest razor file at 885 lines (`wc -l`, Validation log).
- path:src/blazor/ArggonStores.Web/Pages/Orders.razor:555 "@code {" — `Orders.razor` keeps roughly its last 330 lines as an inline `@code` block in the same file.
- path:src/blazor/ArggonStores.Web/Components/ProductFormModal.razor:313 "@code {" — `ProductFormModal.razor` (751 lines) also keeps code inline from line 313 to end of file.
- path:src/blazor/ArggonStores.Web/Pages/Subscription.razor:1 "@page \"/inventory/subscription\"" — `Subscription.razor` is the third-largest razor file at 722 lines (`wc -l`, Validation log).
- path:src/blazor/ArggonStores.Web/Components/Storefront/StorefrontCatalog.razor.cs:1 "using Microsoft.AspNetCore.Components;" — largest code-behind is `StorefrontCatalog.razor.cs` at 527 lines, showing the split pattern is applied unevenly.
- Scale by count: 108 `.razor` files (19320 lines), 29 `.razor.cs` files (4631 lines), and 81 razor files contain an inline `@code` block (see Validation log); path:src/blazor/ArggonStores.Web/Pages/Orders.razor:555 "@code {" is the inline pattern and path:src/blazor/ArggonStores.Web/Components/Storefront/StorefrontCatalog.razor.cs:1 "using Microsoft.AspNetCore.Components;" is the code-behind pattern.
- path:src/blazor/ArggonStores.Web/Components/UI/QueryStateView.razor:1 "@namespace ArggonStores.Web.Components.UI" — a shared loading/error/empty wrapper exists.
- path:src/blazor/ArggonStores.Web/Pages/Reports.razor:33 "<QueryStateView Result=\"reportResult\" Context=\"storeReport\">" — `QueryStateView` is used in `Reports.razor`, its only page usage by `rg -n 'QueryStateView' src/blazor` (see Validation log).
- path:src/blazor/ArggonStores.Web/Pages/Customers.razor:40 "<EmptyState Icon=\"error\" Title=\"Error de carga\" Description=\"@loadError\" />" — other pages hand-roll the same loading, error and empty branches with `LoadingSpinner` and `EmptyState` (22 and 40 mentions by count).
- path:src/blazor/ArggonStores.Web/Pages/Dashboard.razor:22 "<LoadingSpinner />" — dashboard repeats the manual spinner branch instead of using `QueryStateView`.
- path:src/blazor/ArggonStores.Web/Components/UI/ModalDialog.razor:9 "role=\"dialog\"" — modal duplication is reduced by a shared `ModalDialog`, used directly by many modals.
- path:src/blazor/ArggonStores.Web/Components/UI/ModalSheet.razor:9 "<ModalDialog Open=\"true\"" — `ModalSheet` wraps `ModalDialog`, giving two shared modal shells that callers choose between.
- path:src/blazor/ArggonStores.Web/Components/ProductFormModal.razor:16 "<ModalDialog Open=\"true\"" — even the 751-line product form reuses the shared dialog shell, so modal chrome is not the duplication problem; page-level state branches are.
- path:src/blazor/ArggonStores.Web/Layouts/ManagerLayout.razor:3 "@inject IAuthState AuthState" — layouts inject many services directly (161 `@inject` lines under `src/blazor` by count), so composition is spread across razor files rather than concentrated.

### Accessibility

- path:src/blazor/ArggonStores.Web/wwwroot/index.html:41 "<div id=\"loading-screen\" role=\"status\" aria-live=\"polite\" class=\"flex items-center justify-center h-screen bg-surface\">" — the static loading screen is a polite status region.
- path:src/blazor/ArggonStores.Web/Components/UI/SkipLink.razor:5 "<a href=\"@Target\" class=\"skip-link visually-hidden\" data-testid=\"skip-to-main\" @onclick=\"FocusMainAsync\">Saltar al contenido principal</a>" — a skip-to-main link component exists.
- path:src/blazor/ArggonStores.Web/Layouts/PosLayout.razor:14 "<SkipLink />" — the skip link is mounted in `PosLayout` (and likewise in manager and public layouts by the same pattern).
- path:src/blazor/ArggonStores.Web/Layouts/ManagerLayout.razor:15 "<SkipLink />" — manager layout also mounts the skip link.
- path:src/blazor/ArggonStores.Web/Components/UI/ModalDialog.razor:10 "aria-modal=\"true\"" — the shared dialog enforces modal semantics.
- path:src/blazor/ArggonStores.Web/Components/UI/ModalDialog.razor:54 "$\"{nameof(ModalDialog)} requires a non-empty {nameof(LabelledBy)} or {nameof(Label)} so the dialog has an accessible name.\"" — `ModalDialog` throws when rendered without an accessible name, an enforced a11y contract.
- path:src/blazor/ArggonStores.Web/Components/UI/Toast.razor:10 "role=\"@AriaRole\" aria-live=\"@AriaLive\" aria-atomic=\"true\"" — toasts expose role and live-region attributes parametrically.
- path:src/blazor/ArggonStores.Web/Components/Storefront/StorefrontCartLiveRegion.razor:1 "<div data-testid=\"cart-live-region\" aria-live=\"polite\" class=\"sr-only\">" — cart changes are announced through a dedicated polite live region.
- path:src/blazor/ArggonStores.Web/Pages/Orders.razor:310 "<button type=\"button\" @onclick=\"CloseOrderDetails\" aria-label=\"Cerrar\" data-testid=\"order-detail-close\" class=\"shrink-0 -mr-2 -mt-2 inline-flex items-center justify-center min-h-11 min-w-11 rounded-full text-on-surface-variant hover:bg-surface-container transition-colors\">" — icon-only close buttons carry `aria-label` and a minimum touch target class in this example.
- path:src/blazor/ArggonStores.Web/Pages/CashShifts.razor:19 "<label class=\"text-sm text-on-surface-variant\">Desde:</label>" — this label has no `for` attribute and does not wrap the following date input, so the association is missing in markup.
- path:src/blazor/ArggonStores.Web/Pages/CashShifts.razor:23 "<label class=\"text-sm text-on-surface-variant\">Hasta:</label>" — the paired end-date label has the same missing association.
- path:src/blazor/ArggonStores.Web/Pages/StoreSettings.razor:194 "<label class=\"text-sm text-on-surface-variant\">Modo</label>" — the Mercado Pago mode label likewise lacks `for` and does not wrap its `select` (the `select` begins on the next line).
- path:src/blazor/ArggonStores.Web/Pages/Customers.razor:119 "<label for=\"cust-name\" class=\"block text-sm font-medium text-on-surface/70 mb-1\">Nombre y apellido *</label>" — other forms do link labels with `for`, so the unlinked labels above are inconsistencies, not a house style.
- path:src/blazor/ArggonStores.Web/Components/ProductCard.razor:42 "<img src=\"@PrimaryImage.Url\"" — product images are few (6 `<img` tags by count) and `ProductCard` sets `alt="@Product.Name"` on the following lines, so image alt is not the main a11y gap.
- path:src/blazor/ArggonStores.Web/Layouts/PublicLayout.razor:16 "<img src=\"logo.svg\" alt=\"\" class=\"w-7 h-7 text-white shrink-0\" />" — decorative logo images correctly use empty `alt`.
- path:src/blazor/ArggonStores.Web/Components/UI/Toast.razor:17 "<button type=\"button\" class=\"toast-close sticky top-0 self-start ml-auto shrink-0 -m-[6px] rounded-lg focus:ring-2 p-[6px] inline-flex h-[44px] w-[44px] items-center justify-center @GetCloseButtonClasses()\" @onclick=\"Close\" aria-label=\"Cerrar\" aria-keyshortcuts=\"Escape\" title=\"Cerrar (Esc)\">" — the toast close button shows the intended pattern of label plus keyboard shortcut hint.
- A11y counts by `rg -c` under `src/blazor` (see Validation log): `aria-label` 96, `aria-live` 11, `aria-describedby` 26, `aria-expanded` 7, `aria-hidden` 54, `role=` 128, `<label` 80, `for="` 28, `data-testid` 491, `<button` 204; path:src/blazor/ArggonStores.Web/Components/UI/ModalDialog.razor:9 "role=\"dialog\"" is one of the 7 `role="dialog"` hits and path:src/blazor/ArggonStores.Web/Components/UI/ModalDialog.razor:10 "aria-modal=\"true\"" is one of the 7 `aria-modal` hits.

### Tailwind build setup

- path:src/blazor/ArggonStores.Web/package.json:6 "\"build:css\": \"npx @tailwindcss/cli -i ./Styles/app.css -o ./wwwroot/css/app.css --minify --content './**/*.razor' --content './**/*.html'\"" — CSS is built by the Tailwind CLI v4 scanning razor and html files.
- path:src/blazor/ArggonStores.Web/package.json:15 "\"@tailwindcss/cli\": \"^4.3.5\"" — Tailwind is a devDependency invoked through `npx`, pinned in `package-lock.json` beside it.
- path:src/blazor/ArggonStores.Web/package.json:8 "\"test\": \"echo \\\"Error: no test specified\\\" && exit 1\"" — the npm `test` script is the default failing stub, so JS has no npm test harness.
- path:src/blazor/ArggonStores.Web/Styles/app.css:1 "@import \"tailwindcss\";" — source CSS uses the Tailwind v4 CSS-first import, with custom layers and font-face rules below.
- path:src/blazor/ArggonStores.Web/Styles/app.css:27 ".skip-link {" — skip-link styling lives in source CSS and is compiled into the bundle.
- path:src/blazor/ArggonStores.Web/wwwroot/css/app.css:1 "/*! tailwindcss v4.3.5 | MIT License | https://tailwindcss.com */" — the committed output bundle is minified to one line and its banner matches the `^4.3.5` range in `package.json` (see Validation log for `wc -l` and sizes).
- path:src/blazor/ArggonStores.Web/Dockerfile:4 "RUN npm ci" — the Docker image rebuilds CSS in a dedicated `node:26-alpine` stage before the .NET publish stage.
- path:src/blazor/ArggonStores.Web/Dockerfile:6 "RUN npm run build:css" — the CSS stage runs the same npm script, then copies the built bundle into the publish tree.
- path:.github/workflows/ci.yml:58 "npm --prefix src/blazor/ArggonStores.Web run build:css" — CI also runs `build:css` explicitly before building, confirming `dotnet build` alone does not produce fresh CSS.
- path:scripts/ci/run-local-ci.sh:336 "step_tailwind() {" — local CI has a dedicated tailwind step (with `npm ci` at line 339 and `build:css` at line 340) separate from the build step.
- path:src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:1 "<Project Sdk=\"Microsoft.NET.Sdk.BlazorWebAssembly\">" — the csproj contains no Tailwind or npm MSBuild target, so CSS freshness depends on running the npm script or the Docker stage.

### Test projects and counts

- path:ArggonStores.slnx:1 "<Solution>" — the solution lists three test projects: Api.Tests, Web.Tests and E2E.Tests (paths in Validation log).
- path:tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj:4 "<TargetFramework>net11.0</TargetFramework>" — Api.Tests targets net11.0.
- path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:4 "<TargetFramework>net11.0</TargetFramework>" — Web.Tests targets net11.0.
- path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:4 "<TargetFramework>net11.0</TargetFramework>" — E2E.Tests targets net11.0.
- Api counts by `rg -c` (see Validation log): 445 `.cs` files, `[Fact` sum 3042, `[Theory` sum 279, `InlineData` sum 1115; path:tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj:23 "<PackageReference Include=\"xunit\" />" is the framework behind those counts.
- Web counts by `rg -c` (see Validation log): 249 `.cs` files, `[Fact` sum 2194, `[Theory` sum 168, `InlineData` sum 594; path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:15 "<PackageReference Include=\"xunit\" />" is the framework behind those counts.
- E2E counts by `rg -c` (see Validation log): 29 `.cs` files, `[Fact` sum 61, `[Theory` sum 10, `InlineData` sum 26; path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:17 "<PackageReference Include=\"xunit\" />" is the framework behind those counts.
- Totals by `rg -c` over all `tests`: `[Fact` sum 5297 and `[Theory` sum 457 (see Validation log); path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:16 "<PackageReference Include=\"xunit.runner.visualstudio\" />" is the shared runner package.
- path:tests/ArggonStores.Web.Tests/Usings.cs:1 "global using Xunit;" — Web.Tests globally imports Xunit, consistent with the large Fact count.
- `MemberData` appears 26 times and `ClassData` once across `tests` by `rg -c` (see Validation log), so most theory data is `InlineData`; path:tests/ArggonStores.Web.Tests/Usings.cs:2 "global using Moq;" shows mocking is available globally for the service tests that dominate theory use.

### Categories, traits, skips and flakiness markers

- path:tests/ArggonStores.E2E.Tests/ToastReflowTests.cs:6 "[Trait(\"Category\", \"E2E\")]" — E2E classes carry `Trait("Category", "E2E")`; 24 such trait lines exist across the E2E project (see Validation log).
- path:tests/ArggonStores.Api.Tests/Billing/Receptor/ArcaHomologacionSmokeTests.cs:8 "[Trait(\"Category\", \"ArcaSmoke\")]" — the only non-E2E category trait in Api.Tests is `ArcaSmoke`, one line by count.
- path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:17 "<PackageReference Include=\"bunit\" />" — Web.Tests has zero `Trait(` lines by count, so `--filter "Category!=E2E"` does not subdivide Web.Tests at all.
- Skip counts: `rg -c 'Skip\s*='` summed 0 in each of the three test projects, and `rg -n '\bSkip\b\s*=' tests` exited 1 with no lines (see Validation log); path:tests/ArggonStores.Web.Tests/Usings.cs:1 "global using Xunit;" — there are no `[Fact(Skip=...)]` hidden skips in the counted xUnit surface.
- Flaky literal: `rg -ni 'flaky|quarantin'` over tests, src, .github and scripts matched only an icon-font name and one string literal, no flaky trait or quarantine list (see Validation log); path:tests/ArggonStores.Web.Tests/Services/QueryCacheServiceRetryTest.cs:90 "\"key-flaky\"," is a cache-key string in a retry-behaviour test, not a flake marker.
- path:tests/ArggonStores.E2E.Tests/KeyboardEnterActivationTests.cs:17 "private const int BurstAttempts = 3;" — flakiness is handled by handwritten retry loops instead of a marker: the keyboard test allows 3 burst attempts.
- path:tests/ArggonStores.E2E.Tests/KeyboardEnterActivationTests.cs:381 "catch (PlaywrightException) when (attempt < BurstAttempts)" — the burst loop retries on Playwright exceptions until the attempt budget is spent.
- path:tests/ArggonStores.E2E.Tests/KeyboardEnterActivationTests.cs:371 "await Page.WaitForTimeoutAsync(500);" — the same loop waits a fixed 500 ms between burst attempts.
- path:tests/ArggonStores.E2E.Tests/PlaywrightPageTestBase.cs:325 "if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < 5)" — login seeding retries up to 5 times on HTTP 429 with `Retry-After` delays.
- path:.github/workflows/ci.yml:245 "echo \"E2E failed without traces; retrying once with traces enabled\"" — CI retries the whole E2E run once with tracing when the first run fails without traces.
- `Task.Delay` appears 34 times across `tests` by `rg -c` (see Validation log); path:tests/ArggonStores.Web.Tests/TestWait.cs:21 "await Task.Delay(pollMilliseconds);" is the shared polling helper rather than sleep-and-hope in most cases, but fixed delays such as path:tests/ArggonStores.E2E.Tests/SignalRJourneyTests.cs:115 "await Task.Delay(300);" still exist.
- path:tests/ArggonStores.Web.Tests/CultureSensitiveCollection.cs:5 "[CollectionDefinition(nameof(CultureSensitiveCollection), DisableParallelization = true)]" — culture-sensitive Web.Tests are serialised in a non-parallel collection; path:tests/ArggonStores.Web.Tests/Services/FormattingLocaleTest.cs:6 "[Collection(nameof(CultureSensitiveCollection))]" is one usage.
- Parallelism guards: E2E collection serialisation is through path:tests/ArggonStores.E2E.Tests/E2ECollection.cs:3 "[CollectionDefinition(\"E2E\")]" with the fixture on the next line.

### E2E harness (Playwright and Aspire)

- path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:12 "<PackageReference Include=\"Aspire.Hosting.Testing\" />" — E2E boots the real AppHost through Aspire testing APIs.
- path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:14 "<PackageReference Include=\"Deque.AxeCore.Playwright\" />" — Axe accessibility checks run inside Playwright tests.
- path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:16 "<PackageReference Include=\"Microsoft.Playwright.Xunit\" />" — Playwright's xUnit integration provides the `PageTest` base.
- path:tests/ArggonStores.E2E.Tests/E2EAppHostFixture.cs:32 "var appHost = await DistributedApplicationTestingBuilder" — the fixture builds a `DistributedApplication` from the AppHost project.
- path:tests/ArggonStores.E2E.Tests/E2EAppHostFixture.cs:16 "public string PosBaseUrl => _posBaseUrl ??= App.GetEndpoint(\"pos\").ToString();" — tests navigate to the `pos` endpoint exposed by the AppHost model.
- path:tests/ArggonStores.E2E.Tests/E2EAppHostFixture.cs:20 "public static TimeSpan StartupTimeout =>" — startup timeout is 5 minutes on CI and 30 seconds locally (next lines).
- path:tests/ArggonStores.E2E.Tests/E2EAppHostFixture.cs:25 "public static TimeSpan AssertionTimeout =>" — assertion timeout defaults to 30 seconds and is overridable by `E2E_ASSERTION_TIMEOUT_SECONDS`.
- path:tests/ArggonStores.E2E.Tests/PlaywrightPageTestBase.cs:13 "public abstract class PlaywrightPageTestBase : PageTest" — all browser tests derive from a shared `PageTest` base that seeds sessions and partitions rate-limit IPs.
- path:tests/ArggonStores.E2E.Tests/PlaywrightPageTestBase.cs:12 "[Collection(\"E2E\")]" — browser tests run in the serial `E2E` collection sharing one AppHost fixture.
- path:tests/ArggonStores.E2E.Tests/E2ECollection.cs:4 "public sealed class E2ECollection : ICollectionFixture<E2EAppHostFixture>" — one AppHost fixture serves the whole E2E collection.
- path:tests/ArggonStores.E2E.Tests/PlaywrightPageTestBase.cs:30 "private static readonly bool TracingEnabled = IsTruthy(Environment.GetEnvironmentVariable(\"E2E_TRACE\"));" — Playwright tracing is opt-in via environment variable, matching the CI retry-with-traces step.
- path:tests/ArggonStores.E2E.Tests/AccessibleNameTests.cs:21 "var results = await form.RunAxe(RuleOptions(\"label\"));" — Axe rules are scoped per test (label, select-name, contrast) rather than a blanket full-page sweep.
- path:tests/ArggonStores.E2E.Tests/AccessibleNameTests.cs:71 "private static AxeRunOptions RuleOptions(string rule) => new()" — each Axe test builds its own `AxeRunOptions` for the single rule under test.
- path:tests/ArggonStores.E2E.Tests/OrdersReflowTests.cs:184 "AssertNoContrastViolations(await table.RunAxe(ContrastOnly), \"the orders table\");" — reflow tests also run scoped Axe contrast checks.
- E2E scale gap: 61 Fact plus 10 Theory in E2E versus 2194 plus 168 in Web.Tests (see counts above); path:tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj:15 "<PackageReference Include=\"Microsoft.Playwright\" />" browser coverage is therefore thin relative to bUnit coverage, and most journeys (POS login, orders, checkout, SignalR) are covered by a handful of classes listed in Validation log `ls`.

### Coverage configuration

- path:coverlet.runsettings:7 "<Format>cobertura</Format>" — coverage output format is Cobertura.
- path:coverlet.runsettings:8 "<Include>[ArggonStores.Domain]*,[ArggonStores.Application]*</Include>" — only Domain and Application assemblies are included; `ArggonStores.Web`, `ArggonStores.Api` and `ArggonStores.Infrastructure` are excluded from measurement.
- path:coverlet.runsettings:9 "<SingleHit>true</SingleHit>" — single-hit collection is enabled, so assembly-level merging is left to the gate script.
- path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:19 "<PackageReference Include=\"coverlet.collector\" />" — Web.Tests references the collector even though the runsettings filter excludes the Web assembly.
- path:tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj:12 "<PackageReference Include=\"coverlet.collector\" />" — Api.Tests also references the collector for the same shared runsettings.
- path:.github/workflows/ci.yml:82 "dotnet test tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj --no-build --no-restore --settings coverlet.runsettings --results-directory \"$RESULTS_DIR\" --logger \"trx;LogFileName=$RESULTS_DIR/api.trx\"" — CI runs Api.Tests with the coverlet runsettings.
- path:.github/workflows/ci.yml:83 "dotnet test tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj --no-build --no-restore --settings coverlet.runsettings --results-directory \"$RESULTS_DIR\" --logger \"trx;LogFileName=$RESULTS_DIR/web.trx\"" — CI runs Web.Tests with the same runsettings, so its coverage files are produced but filtered to Domain and Application.
- path:.github/workflows/ci.yml:108 "- name: Enforce coverage gate" — a dedicated gate step parses the Cobertura reports after tests.
- path:.github/workflows/ci.yml:119 "\"ArggonStores.Domain\": 0.70," — minimum line coverage for Domain is 70 percent.
- path:.github/workflows/ci.yml:120 "\"ArggonStores.Application\": 0.50," — minimum line coverage for Application is 50 percent.
- path:scripts/ci/run-local-ci.sh:272 "step_coverage() {" — local CI mirrors the same gate in a `coverage` step.
- path:concurrent-local.runsettings:11 "<DataCollector friendlyName=\"blame\" enabled=\"True\">" — the concurrent-local runsettings instead enables blame hang dumps; it is not the coverage settings file.
- path:Directory.Packages.props:15 "<PackageVersion Include=\"coverlet.collector\" Version=\"10.1.1\" />" — coverlet collector is centrally pinned at 10.1.1.

### Testcontainers usage

- path:tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj:22 "<PackageReference Include=\"Testcontainers.PostgreSql\" />" — Testcontainers is used only by Api.Tests; Web.Tests and E2E.Tests have no Testcontainers reference.
- path:tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainer.cs:4 "using Testcontainers.PostgreSql;" — the shared fixture imports the PostgreSql container API.
- path:tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainer.cs:8 "public static class SharedPostgreSqlContainer" — one static shared container serves the Api.Tests suite with retain-count lifetime management.
- path:tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainer.cs:26 "var builder = new PostgreSqlBuilder(\"postgres:16\")" — the container image is pinned to `postgres:16`.
- path:tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainer.cs:44 "public static string GetConnectionString(string databaseName)" — per-test databases are created against the one container by database name.
- path:tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainerLease.cs:3 "public sealed class SharedPostgreSqlContainerLease : IAsyncLifetime" — tests lease the shared container through an xUnit async-lifetime fixture.
- path:tests/ArggonStores.Api.Tests/Migrations/DbCheckScriptsTests.cs:12 "public class DbCheckScriptsTests : IClassFixture<SharedPostgreSqlContainerLease>" — migration and DB-check tests are the primary consumers.
- Testcontainers scale by count: 19 files under `tests` mention `Testcontainers|PostgreSqlContainer` (see Validation log); path:tests/ArggonStores.Api.Tests/Migrations/StockMovementDoubleCountDryRunTests.cs:38 "SharedPostgreSqlContainer.Retain();" is the manual retain pattern used where a class fixture is not enough.
- path:tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainerConcurrencyTests.cs:6 "[CollectionDefinition(\"SharedPostgreSqlContainerConcurrency\", DisableParallelization = true)]" — container concurrency itself is tested under a non-parallel collection.

### bUnit usage in Web.Tests

- path:tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj:17 "<PackageReference Include=\"bunit\" />" — bUnit is referenced by Web.Tests only.
- path:Directory.Packages.props:14 "<PackageVersion Include=\"bunit\" Version=\"2.15.2\" />" — bUnit is centrally pinned at 2.15.2.
- path:tests/ArggonStores.Web.Tests/Usings.cs:3 "global using Bunit;" — `Bunit` namespace is globally imported for the whole Web.Tests project.
- path:tests/ArggonStores.Web.Tests/Pages/DashboardPageTest.cs:8 "public class DashboardPageTest : BunitContext" — page tests derive from `BunitContext` (135 files match `Bunit|TestContext|RenderComponent|Render<` by count).
- path:tests/ArggonStores.Web.Tests/Pages/UnifiedLoginTest.cs:14 "public class UnifiedLoginTest : BunitContext" — login tests also use `BunitContext` plus `BunitNavigationManager` for redirect assertions.
- path:tests/ArggonStores.Web.Tests/Pages/UnifiedLoginTest.cs:142 "var nav = Services.GetRequiredService<BunitNavigationManager>();" — navigation is asserted through bUnit's fake navigation manager rather than a real browser.
- path:tests/ArggonStores.Web.Tests/Pages/WithdrawalRequestsPageTest.cs:17 "JSInterop.Mode = JSRuntimeMode.Loose;" — component tests typically set `JSInterop.Mode = JSRuntimeMode.Loose`, accepting any JS call without verifying it.
- path:tests/ArggonStores.Web.Tests/Services/SessionHintTest.cs:34 "JSInterop.Mode = JSRuntimeMode.Strict;" — a minority of tests use Strict mode (14 Strict lines vs 73 Loose lines by count).
- path:tests/ArggonStores.Web.Tests/Services/ReceiptPrintServiceTest.cs:10 "private readonly Mock<IJSRuntime> _jsRuntime = new();" — service-level JS tests mock `IJSRuntime` with Moq instead of using bUnit's JSInterop fake.
- path:tests/ArggonStores.Web.Tests/Services/OnChangeSubscriberIsolationTest.cs:191 "private sealed class FakeJsRuntime : IJSRuntime" — at least one suite hand-rolls a fake `IJSRuntime` and `IJSObjectReference`, duplicating what bUnit Strict mode already provides.
- path:tests/ArggonStores.Web.Tests/A11yStaticUiTest.cs:31 "[Fact]" — static a11y tests read `index.html` and `app.css` from disk (see `LoadWeb` at line 7) and assert markup strings, complementing rather than replacing rendered-DOM checks.
- path:tests/ArggonStores.Web.Tests/A11yStaticUiTest.cs:38 "Assert.Contains(\"role=\\\"status\\\"\", loading);" — the static test asserts the loading screen's status role directly on the HTML file.
- path:tests/ArggonStores.Web.Tests/Components/UI/QueryStateViewTest.cs:10 "var cut = Render<QueryStateView<string>>(p => p.Add(c => c.Result, QueryResult<string>.Loading()));" — shared UI components do have focused bUnit render tests, including the under-adopted `QueryStateView`.
- path:tests/ArggonStores.Web.Tests/Components/UI/QueryStateViewTest.cs:12 "Assert.Single(cut.FindAll(\"svg.animate-spin\"));" — spinner presence is asserted by CSS class in rendered markup.

## Validation log

Commands are exact as run in `/home/arggondev/.local/share/opencode/worktree/bda0ba/tidy-wolf`. Test execution was NOT run: see the build-artifact check below. No `dotnet build` was run.

- `ls -R docs/research/baseline 2>/dev/null; ls docs/research/baseline/` → `ls: cannot access 'docs/research/baseline': No such file or directory` (directory created by writing this file).
- `find src/blazor -name '*.razor' | wc -l` → `108`; `find src/blazor -name '*.razor.cs' | wc -l` → `29`; `find src/blazor -name '*.cs' | wc -l` → `177`.
- `find src/blazor -name '*.razor' -exec wc -l {} + | sort -rn | head -n 25` → top lines: `885 src/blazor/ArggonStores.Web/Pages/Orders.razor`, `751 .../Components/ProductFormModal.razor`, `722 .../Pages/Subscription.razor`, `652 .../Pages/SalesHistory.razor`, `622 .../Components/Billing/ReceptorBillingSection.razor`; total razor `19320`.
- `find src/blazor -name '*.razor.cs' -exec wc -l {} + | sort -rn | head -n 20` → top: `527 .../StorefrontCatalog.razor.cs`, `462 .../Pages/StoreSettings.razor.cs`, `384 .../Pages/Storefront.razor.cs`; total code-behind `4631`.
- `wc -l $(find src/blazor -name '*.razor' -o -name '*.razor.cs' -o -name '*.cs') | sort -rn | head -n 5` → `1027 src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs`, `885 .../Pages/Orders.razor`, `751 .../Components/ProductFormModal.razor`.
- `rg -n 'RenderMode|InteractiveServer|InteractiveWebAssembly|InteractiveAuto|@rendermode|render-mode' src/blazor tests` → no output lines.
- `cat -n src/blazor/ArggonStores.Web/App.razor` and `cat -n src/blazor/ArggonStores.Web/ArggonStores.Web.csproj` → SDK `Microsoft.NET.Sdk.BlazorWebAssembly` at csproj line 1; `Wasm` packages at lines 16-17.
- `rg -l 'IJSRuntime' src/blazor | wc -l` → `36`; `rg -c 'IJSRuntime' src/blazor | awk -F: '{s+=$2} END{print s}'` → `45`; `rg -c 'Invoke(Void)?Async' src/blazor | awk -F: '{s+=$2} END{print s}'` → `226`; `rg -l 'IJSRuntime|JSInterop|InvokeAsync|InvokeVoidAsync' src/blazor | wc -l` → `75` files including components, layouts, pages and services.
- `find src/blazor/ArggonStores.Web/wwwroot/js -name '*.js' | xargs wc -l | sort -rn` → `1267 total`, `289 toast.js`, `283 receipt-print.js`, `123 barcode.js`, `120 modalDialog.js`, `117 mercadopago.js`, `98 keyboard.js`, 20 files total.
- `rg -n '@inject IJSRuntime|JSRuntime.*Inject|\[Inject\].*JSRuntime' src/blazor | wc` via `rg -c` sum → `18` `@inject IJSRuntime` lines; `rg -c '@inject' src/blazor` sum → `161`.
- `rg -l 'HttpClient' src/blazor | wc -l` → `7`; `rg -c 'HttpClient' src/blazor` sum → `16`; `rg -n 'IHttpClientFactory|AddHttpClient|GetFromJson|PostAsJson|SendAsync' src/blazor` matched only `SendAsync` and `PostAsJsonAsync` call sites, no factory registration.
- `rg -n 'Fluxor|Redux|MudBlazor|Radzen' src/blazor Directory.Packages.props src/blazor/ArggonStores.Web/ArggonStores.Web.csproj` → no output lines.
- `ls src/blazor/ArggonStores.Web/Services/Abstractions/*.cs | wc -l` → `50`; `ls src/blazor/ArggonStores.Web/Services/*.cs | wc -l` → `69`.
- `rg -n 'CascadingValue|CascadingState' src/blazor` → only `PosLayout.razor:80,82,115,117` (PosOverlayOutlet and PosDrawerOpen).
- `rg -l '@code' src/blazor -g '*.razor' | wc -l` → `81`; `rg -c 'StateHasChanged' src/blazor` sum → `95`; `rg -c 'OnInitializedAsync' src/blazor` sum → `45`; `rg -c 'isLoading' src/blazor` sum → `138`; `rg -c 'ErrorMessage' src/blazor` sum → `52`.
- `rg -n 'QueryStateView' src/blazor tests` → definition in `Components/UI/QueryStateView.razor`, page usage only `Pages/Reports.razor:33,171`, tests in `QueryStateViewTest.cs`.
- `rg -c 'LoadingSpinner' src/blazor` sum → `22`; `rg -c 'EmptyState' src/blazor` sum → `40`; `rg -n 'ModalDialog|ModalSheet' src/blazor` showed `ModalDialog` used by many modals and `ModalSheet` wrapping it at `Components/UI/ModalSheet.razor:9`.
- A11y counts via `rg -c` sums over `src/blazor`: `aria-label` 96, `aria-live` 11, `aria-describedby` 26, `aria-expanded` 7, `aria-hidden` 54, `aria-pressed` 3, `aria-current` 5, `role=` 128, `role="dialog"` 7, `aria-modal` 7, `aria-labelledby` 8, `aria-invalid` 21, `<label` 80, `for="` 28, `<button` 204, `<img` 6, `data-testid` 491, `tabindex` 34, `@onkeydown` 20.
- Tailwind: `cat -n src/blazor/ArggonStores.Web/package.json` → `build:css` at line 6, `@tailwindcss/cli ^4.3.5` at line 15; `wc -l src/blazor/ArggonStores.Web/Styles/app.css src/blazor/ArggonStores.Web/wwwroot/css/app.css` → `579` and `1`; `ls -lh` → Styles 19K, bundle 109K; `rg -n 'tailwind|build:css|npm ci' src/blazor/ArggonStores.Web/Dockerfile .github/workflows/ci.yml scripts/ci/run-local-ci.sh` → Dockerfile lines 4 and 6, ci.yml line 58, run-local-ci.sh lines 336,339,340.
- Test projects: `find tests -name '*.csproj'` → `tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj`, `tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj`, `tests/ArggonStores.E2E.Tests/ArggonStores.E2E.Tests.csproj`.
- Per-project counts, exact loop output: Api.Tests `cs: 445`, `Fact sum=3042`, `Theory sum=279`, `InlineData sum=1115`, `Trait sum=1`, `Skip= sum=0`; Web.Tests `cs: 249`, `Fact sum=2194`, `Theory sum=168`, `InlineData sum=594`, `Trait sum=0`, `Skip= sum=0`; E2E.Tests `cs: 29`, `Fact sum=61`, `Theory sum=10`, `InlineData sum=26`, `Trait sum=24`, `Skip= sum=0`. Command shape: `rg -c '\[Fact' <dir> | awk -F: '{s+=$2} END{print s+0}'` (same shape for `[Theory`, `InlineData`, `Trait(`, `Skip\s*=`).
- Totals: `rg -c '\[Fact' tests` sum → `5297`; `rg -c '\[Theory' tests` sum → `457`; `rg -c 'MemberData' tests` sum → `26`; `rg -c 'ClassData' tests` sum → `1`.
- Traits: `rg -o 'Trait\("[^"]+",\s*"[^"]+"\)' tests | sort | uniq -c` → 24 lines `Trait("Category", "E2E")` (one per E2E class file) and 1 line `Trait("Category", "ArcaSmoke")` in `ArcaHomologacionSmokeTests.cs:8`.
- Skips: `rg -n '\bSkip\b\s*=' tests; echo exit:$?` → exit `1` (no matches); `rg -ni 'flaky|quarantin' tests src .github scripts` → only `IconFont/all-icon-names.txt:1513:flaky` and `QueryCacheServiceRetryTest.cs:90:"key-flaky",`.
- `rg -c 'Task\.Delay' tests` sum → `34`; `rg -n 'Task\.Delay|Thread\.Sleep' tests` listed hits in Web.Tests helpers, E2E SignalR/product-images, and Api hub tests.
- `rg -c 'JSRuntimeMode.Loose' tests/ArggonStores.Web.Tests` sum → `73`; `rg -c 'JSRuntimeMode.Strict' tests/ArggonStores.Web.Tests` sum → `14`; `rg -l 'Bunit|TestContext|RenderComponent|Render<' tests/ArggonStores.Web.Tests | wc -l` → `135`.
- `rg -l 'Testcontainers|PostgreSqlContainer' tests | wc -l` → `19`; `rg -n 'PostgreSqlBuilder|postgres:16' tests/ArggonStores.Api.Tests/Common/SharedPostgreSqlContainer.cs` → line 26.
- E2E harness: `ls tests/ArggonStores.E2E.Tests/` → 29 `.cs` files including `E2EAppHostFixture.cs`, `PlaywrightPageTestBase.cs`, `E2ECollection.cs` and journey/reflow/accessibility classes; `rg -n 'Playwright|Axe|DistributedApplication|Aspire|CollectionDefinition' tests/ArggonStores.E2E.Tests` matched the csproj packages, fixture, base class and Axe tests cited above.
- Coverage: `rg -n 'coverlet|coverage|reportgenerator|Cobertura' .github/workflows/ci.yml scripts/ci/run-local-ci.sh coverlet.runsettings` → ci.yml test lines 82-83, gate at line 108, minima lines 119-120 (Domain 0.70, Application 0.50); run-local-ci.sh lines 265,269,272.
- Build-artifact check (decides test run): `ls -la src/blazor/ArggonStores.Web/bin tests/ArggonStores.Web.Tests/bin tests/ArggonStores.Api.Tests/bin` → `No such file or directory` for all three; `find . -name '*.dll' -path '*/bin/*'` → no lines. Therefore `dotnet test --filter "Category!=E2E" --no-build` was NOT run, and no build was attempted, per brief.
- `rg -c "path:" docs/research/baseline/b4-frontend-tests.md; echo exit:$?` → `189` then `exit:0`.
- `wc -l docs/research/baseline/b4-frontend-tests.md` → `274 docs/research/baseline/b4-frontend-tests.md`.
- `git status --porcelain` → `?? docs/research/` (git collapses untracked files under `docs/research/`; this report is the only file written by this task).
