---
name: blazor-wasm
description: "Applies standalone Blazor WebAssembly rules for ArggonStores.Web. Use when the task says \"new Blazor component\", \"JS interop\", \"Orders.razor\", \"virtualization\", \"bUnit\", or \"accessible label\" in src/blazor."
---

# Blazor WebAssembly

Verified anchors: `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:1` (`Microsoft.NET.Sdk.BlazorWebAssembly`), `Program.cs:12` (`WebAssemblyHostBuilder.CreateDefault`), `Pages/Orders.razor` (885 lines, inline `@code` at :555), `Services/StorefrontCartState.cs` (1027 lines), `Services/ApiClient.cs:15` and `Services/CustomerHttpService.cs:18`, `package.json:6` (`build:css`). Baseline: 36 files mention `IJSRuntime`, 226 `Invoke*Async` mentions, one DI `HttpClient` singleton (`Program.cs:58`), two cart state models.

## Standalone WASM reality

- This app is standalone Blazor WebAssembly only: no render-mode concept, no server prerendering, no `InteractiveServer`/`InteractiveAuto`. A `@rendermode` designation has no influence here — do not add one, and do not write code that assumes prerender (`OnAfterRender` never runs during prerender because there is none; it runs after client render).
- Entry is `WebAssemblyHostBuilder.CreateDefault` + `<script src="_framework/blazor.webassembly.js">` in `wwwroot/index.html`. Static hosting headers own the CSP; a client `script-src` without `wasm-unsafe-eval` will not boot the Mono runtime.
- Authorization is UX only in the browser: always re-check on the server in the API endpoint. Client guards are never the security boundary.
- Keep first load small: trimming is a measured lever for POS/phones, not a default. Enable only after measuring download size with and without it.

## Components: size limits and splitting

- A page/component file over roughly 300 lines, or markup plus a long inline `@code`, must split: code-behind `.razor.cs` for logic, child components for sections, services for data. Anti-example: `Orders.razor` (885 lines, `@code` from :555) and `ProductFormModal.razor` (751 lines). The split pattern already exists, unevenly (`StorefrontCatalog.razor.cs`, 29 code-behind files vs 81 inline `@code` files).
- Contract: data down via `[Parameter]`, events up via `EventCallback` — never `Action`/`Func` parameters, never mutate a parameter (copy to a private field in `OnParametersSet`). Use `@key` on loop items.
- `OnInitializedAsync` must leave a valid renderable state before the first incomplete `await` completes: initialise loading state synchronously, then await. Every page has loading, empty, loaded, and error branches; prefer the shared `QueryStateView` over hand-rolled `LoadingSpinner`/`EmptyState` branches (only `Reports.razor` uses it today).
- Performance: high-level event handlers rerender the whole subtree below them. Pass stable parameters, push handlers down to the smallest component that owns the state, and override `ShouldRender` where a subtree is unchanged.
- Scope an `ErrorBoundary` narrowly around POS widgets so one broken component cannot blank the cashier screen; do not rely on a single root boundary.

## State: service + OnChange today, one cart direction

- Current pattern: scoped/singleton services with a manual `event Action? OnChange` (`ICartState.cs:11`, `IStorefrontCartState.cs:14`, auth and customer session repeat it), plus narrow `CascadingValue`s for layout flags only (`PosLayout.razor:80,115`). There is no Fluxor/Redux — do not assume a store library; follow the service pattern until a deliberate migration.
- Subscribers must unsubscribe (`IDisposable`/`IAsyncDisposable`) and call `StateHasChanged` through the component dispatcher when notified from async callbacks. Two channels today (cart `OnChange` + `OnPendingUndoChanged`) mean two subscriptions to manage — keep new state to one notify event where possible.
- Two cart models coexist (POS `PosCartState`, storefront `StorefrontCartState`, shared `CartStateBase` with 500 ms debounce). Direction: converge on a single cart state shape and persistence path; do not add a third cart model. New cart work goes through `CartStateBase`, not a parallel implementation.
- Persistence across browser sessions is never automatic. Cart/shift state that must survive reload is written explicitly to the storage service (`LocalStorage.cs` lazy JS module); state kept only in memory is lost on refresh by design.

## JS interop discipline

- All JS interop calls are awaited async calls, even when the JS is synchronous.
- Own interop behind a typed service wrapper with a collocated JS module, lazily imported once and reused: private `_module ??=` / cached `IJSObjectReference`, `IAsyncDisposable` to dispose the module. Existing good shapes: `BarcodeScanService.cs:36`, `ReceiptPrintService.cs:27`, `LocalStorage.cs:16`.
- Components must not inject `IJSRuntime` directly (18 `@inject IJSRuntime` lines today; `Toast.razor:3` with 16 `Invoke*Async` mentions is the anti-example). New interop goes in a service; a component touches JS only through a short-lived wrapper when no service exists yet, and that exception is deleted in the same change that formalises it.
- Never repeat the raw `"import"` + stringly-typed `InvokeAsync<T>("name", ...)` boilerplate per call site: one module load, typed C# methods with named arguments, results mapped to DTOs at the boundary.
- Static `<script type="module">` tags in `index.html` (receipt-print, modalDialog) are reserved for boot-time scripts; feature interop uses dynamic import through its service so it is testable and disposable.

## HTTP: ApiClient vs CustomerHttpService, one singleton

- Today: one DI `HttpClient` singleton (`Program.cs:58`, no `IHttpClientFactory`/`AddHttpClient`), plus an ad-hoc bootstrap client before DI exists (`Program.cs:16`). Components never call `HttpClient` directly (only 7 files mention it).
- Merchant/staff traffic goes through `ApiClient`/`IApiClient` (`ApiClient.cs:15`, shared `JsonSerializerOptions` singleton); customer/account traffic goes through the separate `CustomerHttpService` base (`CustomerHttpService.cs:18`, own CSRF/token handling). Pick the base that matches the surface; do not invent a third HTTP path or construct `new HttpClient()` in a service.
- Direction recorded in the backlog is named clients via `IHttpClientFactory`; until that deliberate migration, keep the singleton and do not add factory registration ad hoc in one feature.
- `OnInitializedAsync` API calls must render loading first (above); failures surface through the page's error branch, not an unhandled exception.

## Accessibility checklist

- Every `<label>` either wraps its control or carries `for="id"` matching the control's `id`. Unlinked labels are defects: `CashShifts.razor:19,23` and `StoreSettings.razor:194` lack `for` while `Customers.razor:119` links correctly.
- Every interactive element has an accessible name: visible text, wrapping label, or `aria-label` for icon-only buttons (`Orders.razor:310` close button pattern). Dialogs need an accessible name (`ModalDialog` enforces `LabelledBy`/`Label` — keep that contract).
- Live regions: announce async results with `aria-live` (`StorefrontCartLiveRegion`, `Toast` role/live params). Wrap `ValidationSummary` in a `div role="alert"` inside the `EditForm` — it does not announce errors to screen readers by default — without moving focus.
- Keep the skip link in every layout (`SkipLink` in Pos/Manager/Public layouts) and the loading screen as `role="status" aria-live="polite"`.
- Images: meaningful `alt` (product name on `ProductCard`), empty `alt=""` only for decorative assets (layout logo). Touch targets stay at least 44px for POS icon buttons.
- Verify with the existing scoped Axe E2E rules (label, select-name, contrast) rather than a blanket sweep; label fixes must pass the label rule.

## Virtualization and long lists

- `Virtualize` requires all items, placeholders included, at identical height in a single vertical stack. Use it only for fixed-height uniform lists (product rows, sales history rows with fixed row height).
- Variable-height content (cards with dynamic heights, mixed sections) must be paged through the API (`Pagination`, page size capped) instead of forced into `Virtualize`.

## Tailwind: manual build, bundle discipline

- CSS is not built by `dotnet build`. Run `npm --prefix src/blazor/ArggonStores.Web run build:css` (Tailwind CLI v4, `package.json:6`) after adding classes; the committed bundle is `wwwroot/css/app.css`, referenced with a version query in `index.html`.
- CI (`ci.yml:58`), Docker stage (`Dockerfile:6`), and local CI all run `build:css` explicitly. A new class that never reaches the bundle is invisible at runtime — rebuild and commit the bundle with the markup change.
- After rebuilding the Tailwind bundle (`npm run build:css`), bump the `?v=` value on the `css/app.css?v=...` link in `src/blazor/ArggonStores.Web/wwwroot/index.html` in the same change, so clients cannot keep serving the stale bundle.
- Dynamic class names built by string interpolation may be purged by content scanning; use full class names in `.razor`/`.html` source or extend the source CSS deliberately.

## Testability: bUnit Loose vs Strict

- `Web.Tests` uses bUnit 2.15.2 (`BunitContext`); most suites set `JSRuntimeMode.Loose` (73 lines) vs `Strict` (14). Loose accepts any JS call and verifies nothing about the interop contract.
- For any component or service that exercises JS interop, use `Strict` mode and set up the expected module import and `InvokeAsync` calls (or mock the typed wrapper service with Moq, as `ReceiptPrintServiceTest` does). Loose is acceptable only for components with no JS contract in the tested path.
- Service wrappers are the test seam: a component that injects `IJSRuntime` directly forces Loose-mode tests; a component behind a wrapper service is unit-testable without JS. This is the practical reason for the interop rule above.
- Static a11y assertions (`A11yStaticUiTest` reading `index.html`/`app.css`) complement rendered-DOM bUnit checks; neither replaces the scoped Axe E2E label/contrast rules.

## Before / after

Before: direct interop in a component, stringly-typed

```csharp
@inject IJSRuntime JS
await JS.InvokeVoidAsync("toast.show", message);
```

After: typed wrapper service owns the module

```csharp
public sealed class ToastService(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;
    public async Task ShowAsync(string message, CancellationToken ct = default)
    {
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/toast.js");
        await _module.InvokeVoidAsync("show", ct, message);
    }
    public async ValueTask DisposeAsync()
    {
        if (_module is not null) await _module.DisposeAsync();
    }
}
```

Before: unlinked label

```razor
<label class="text-sm">Desde:</label>
<input type="date" @bind="From" />
```

After: linked label with matching id

```razor
<label for="cash-from" class="text-sm">Desde:</label>
<input id="cash-from" type="date" @bind="From" />
```

## Checklist before merging a UI change

- [ ] No `@rendermode`, no prerender assumptions, no `new HttpClient`, no direct `IJSRuntime` in the component
- [ ] Large page split into `.razor.cs`/child components/services; loading state valid before first await
- [ ] Parameters not mutated; `EventCallback` up; `@key` on loops; narrow `ErrorBoundary` where the widget is risky
- [ ] Cart/state change uses the existing service + `OnChange` pattern and unsubscribes; persistence explicit if it must survive reload
- [ ] JS interop behind a disposable typed wrapper; bUnit `Strict` (or wrapper mock) for JS-contract tests
- [ ] Labels linked `for`/`id`, icon buttons named, validation summary in `role="alert"`, skip link intact
- [ ] Long fixed-height list virtualized or paged; `npm run build:css` run and bundle committed when classes changed

## Sources

- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/render-modes.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/javascript-interoperability/index.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/virtualization.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/forms/validation.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/components/lifecycle.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/performance/rendering.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/performance/app-download-size.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/state-management/webassembly.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/security/webassembly/index.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/fundamentals/handle-errors.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/security/content-security-policy.md
