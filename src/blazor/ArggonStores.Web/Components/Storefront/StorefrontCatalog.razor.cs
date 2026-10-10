using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Cart;
using ArggonStores.Web.Helpers;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Storefront catalog view (spec inventory-component-decomposition-056): hero with
/// search, category chips, product grid, pagination, weight-entry modal, cart aside
/// with the checkout form, and the toast host. Extracted verbatim from
/// <c>Storefront.razor</c>, which remains the orchestrator owning the
/// order-confirmation / payment-return flow and decides whether the catalog view is
/// visible. Since task task-split-storefront-catalog-data-plane, the catalog data
/// plane (products/categories/store loading, pagination + <c>?page</c> URL sync,
/// search/debounce, filters, staleness guards) lives in
/// <see cref="StorefrontCatalogDataPlane"/>; this code-behind keeps the view plane
/// (params/events, cart interaction, session glue, boot orchestration).
/// </summary>
/// <remarks>
/// Lifetime contract: the catalog stays MOUNTED for the page's whole visit — the
/// view is gated by <see cref="CatalogActive"/> instead of an if/else. Two
/// observable behaviors depend on this:
/// (1) on a payment-return deep link the catalog boot (cart init, categories,
/// store, products honoring ?page) must still run exactly once in the background
/// while the confirmation renders (pinned by StorefrontPaymentReturnTest), and
/// (2) after "Crear Otro Pedido" the catalog reappears instantly with its retained
/// state, like the pre-extraction inline markup did.
/// </remarks>
public partial class StorefrontCatalog : IDisposable
{
    [Inject]
    private ILogger<StorefrontCatalog> Logger { get; set; } = default!;

    [Inject]
    private IMarketplaceClientService StoreService { get; set; } = default!;

    [Inject]
    private IStorefrontService StorefrontService { get; set; } = default!;

    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private ICustomerSessionState CustomerSession { get; set; } = default!;

    [Inject]
    private IConfiguration Configuration { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    // The add-to-cart flow raises toasts through the service; the HOST markup lives
    // in the StorefrontToastHost child since the data-plane split.
    [Inject]
    private IToastService ToastService { get; set; } = default!;

    // Nullable inject (same convention as StorefrontCartAside.TimeProvider):
    // production DI registers TimeProvider.System (Program.cs) and tests may
    // substitute a FakeTimeProvider; unset it falls back to the system clock.
    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    /// <summary>Orchestrator gate: the catalog view renders only while no order
    /// confirmation or payment return is active (spec 056, orchestrator selection
    /// scenarios). The component itself stays mounted — see the lifetime contract
    /// in the class remarks.</summary>
    [Parameter]
    public bool CatalogActive { get; set; } = true;

    /// <summary>Raised once the store branding resolves so the orchestrator can
    /// render the order-confirmation view's store-scoped bits (currency symbol)
    /// without re-fetching — same background-load semantics as before the
    /// extraction, where the page owned this fetch.</summary>
    [Parameter]
    public EventCallback<PublicStoreDto> OnStoreLoaded { get; set; }

    /// <summary>Raised when the checkout form (inside the cart aside) creates an
    /// order; the orchestrator owns the confirmation and payment flows from there.</summary>
    [Parameter]
    public EventCallback<StorefrontCheckoutOrderCreated> OnOrderCreated { get; set; }

    // Catalog data plane (loads, pagination + URL sync, search/debounce, filters,
    // staleness guards). Component-owned by design — see the class remarks on
    // StorefrontCatalogDataPlane. Built in OnInitialized, the first point where the
    // injected collaborators exist; the renderer never evaluates markup before it,
    // so DataPlane is non-null whenever markup reads it. Created with the LIVE
    // Subdomain parameter (via closure) so mid-load parameter updates are observed
    // exactly as when the data plane lived on this class.
    internal StorefrontCatalogDataPlane DataPlane { get; private set; } = null!;

    // Hero tagline fallback (issue #330, task-issue-68): the generic copy rendered
    // when the store carries no FooterMessage. Single-sourced here so the markup
    // and the bUnit hero assertions reference the same const and cannot drift
    // apart; the page forwards it as Storefront.DefaultHeroTagline for its tests.
    internal const string DefaultHeroTagline =
        "Directo del campo a tu mesa. Cada pieza seleccionada con cuidado para garantizar la mejor calidad y sabor.";

    // Store-configured currency symbol (design D4): from the loaded PublicStoreDto;
    // FormatMoney's overload falls back to "$" when null/whitespace.
    private string? CurrencySymbol => DataPlane.Store?.CurrencySymbol;

    // Central accounts host links render only when configured (task 2.1): in dev the
    // accounts host runs separately (appsettings.Development.json `Accounts:BaseUrl`);
    // unset in an environment means the storefront hides them rather than guessing.
    private string? accountsBaseUrl;

    // Checkout form visibility is catalog state (revealed by "Finalizar Compra"); the
    // form itself (CheckoutFormModel, validation, focus, submit) moved into the
    // StorefrontCheckout child component (refactor-storefront-checkout-extraction,
    // design D1) — the catalog only receives the created order upward via EventCallback.
    private bool showCheckoutForm = false;

    // Subdomain currently loaded (task-issue-7): the two storefront routes
    // (`/storefront/{subdomain}` and `/marketplace/stores/{subdomain}`) reuse the same
    // component instance across same-template SPA navigations, so OnParametersSetAsync
    // compares the incoming Subdomain against this marker and forces a fresh visit
    // (ReloadForSubdomainAsync) whenever they differ. Set only after a load completes;
    // the very first OnParametersSetAsync runs after OnInitializedAsync finished
    // (Blazor awaits init before the first parameter-set callback), so it sees the
    // marker already current and stays out of the way.
    private string loadedSubdomain = string.Empty;

    // Test seam (bug-debouncedsearch-bunit-test-is-flaky-under-load): forwarded from
    // the data plane, where the debounce machinery lives since the data-plane split.
    internal Task? SearchDebounceTaskForTests => DataPlane.SearchDebounceTaskForTests;

    protected override void OnInitialized()
    {
        DataPlane = new StorefrontCatalogDataPlane(
            StoreService,
            StorefrontService,
            NavigationManager,
            Logger,
            TimeProvider,
            () => Subdomain,
            StateHasChanged,
            InvokeAsync,
            store => OnStoreLoaded.InvokeAsync(store));
        CustomerSession.OnChange += OnCustomerSessionChanged;
    }

    protected override async Task OnInitializedAsync()
    {
        // Mark the load cycle's subdomain BEFORE any await (task-issue-7): the clamp
        // path below (deep link beyond the last page) navigates via SyncPageToUrl
        // while this initialization is still in flight, and the renderer may re-enter
        // OnParametersSetAsync for that navigation — the marker must already be
        // current so the reload detection sees those parameter sets as belonging to
        // this same cycle instead of starting a spurious second load.
        loadedSubdomain = Subdomain;

        // URL page sync (pagination task 3.1): ?page is read before the first load so
        // deep links land on the right page (clamped after the load reveals the real
        // totalPages).
        DataPlane.SeedPageFromUrl();

        CartState.SetSubdomain(Subdomain);

        // Design D1 (update-storefront-init-parallelism-and-filter-feedback): cart
        // init, categories, and the store fetch are mutually independent, so they run
        // concurrently. Branch-local catches keep per-failure behavior identical to
        // the sequential version, so the WhenAll aggregate is not relied upon — a
        // failure from CartState.InitializeAsync propagates exactly as the sequential
        // await did (WhenAll rethrows the first exception); only the products load is
        // skipped in that case, never the page as a whole. The
        // OperationCanceledException catch is defensive: none of the three members
        // surfaces OCE today (only LoadStoreAsync consumes disposeCts.Token and it
        // self-catches), but a future member might.
        try
        {
            await Task.WhenAll(CartState.InitializeAsync(), DataPlane.LoadReferenceData());
        }
        catch (OperationCanceledException)
        {
            // Disposal during init is expected and must not be logged as an error.
        }

        // Store-before-products ordering (design D1): the products load stays strictly
        // after the WhenAll — the first render needs branding resolved for currency
        // formatting, and the announcement composed inside the load reads the
        // categories state the WhenAll produces.
        await DataPlane.LoadProducts();

        accountsBaseUrl = Configuration.GetValue<string?>("Accounts:BaseUrl");
        await CustomerSession.InitializeAsync();
        ApplyAuthenticatedSession();

        // Token hygiene (task sweep-stale-guest-order-tokens-from-localstorage):
        // every storefront boot drops envelope entries older than the retention
        // window, so tokens of abandoned pending-payment orders don't persist
        // forever. Failures are non-fatal — the page must still load.
        await OrderTokenStorage.SweepStaleOrderTokensAsync(JSRuntime, Logger);
    }

    // Fresh-visit reload for a changed subdomain (task-issue-7): mirrors
    // OnInitializedAsync's shape — a synchronous reset of every piece of per-store
    // state (view state here, catalog data state in the data plane's
    // ResetForFreshVisit), then cart re-initialization, store + categories in
    // parallel, then products. Nothing from the previous storefront can survive
    // into the new one (storeNotFound included: a navigation from a not-found store
    // to a valid one must render the catalog again).
    //
    // Cancellation/staleness reuses the existing patterns: a pending debounced search
    // is cancelled so it cannot fire a stale load for the previous subdomain, and
    // the loads discard superseded responses via their request-id guards
    // (products additionally cancels its in-flight CTS at entry — WASM fetches are
    // not abortable, so the sequence guard is the real protection). Supersession
    // checks after each await make an interleaved second reload (rapid A→B→C
    // navigation) abandon this one instead of racing its state writes.
    private async Task ReloadForSubdomainAsync()
    {
        var targetSubdomain = Subdomain;

        // Per-store view-plane reset; the data plane resets its catalog state in the
        // same position the combined reset used to run (before the cart re-bind).
        weightModalProduct = null;
        showCheckoutForm = false;
        DataPlane.ResetForFreshVisit();

        // Cart display state: SetSubdomain + InitializeAsync is the documented
        // re-initialization contract — the state reloads the new tenant's storage key
        // and drops the previous storefront's lines/identity inside its mutation gate.
        CartState.SetSubdomain(targetSubdomain);
        await CartState.InitializeAsync();
        if (targetSubdomain != Subdomain)
        {
            return;
        }

        await DataPlane.ReloadCatalogForSubdomain(targetSubdomain);

        if (targetSubdomain == Subdomain)
        {
            loadedSubdomain = targetSubdomain;
        }
    }

    /// <summary>
    /// Pre-fills the checkout form from the customer profile (task 2.2). Only empty
    /// fields are filled, so edits the shopper already made are never clobbered.
    /// </summary>
    private void ApplyAuthenticatedSession()
    {
        if (!CustomerSession.IsAuthenticated || CustomerSession.Customer is null)
            return;

        // Design D3: hand the customer token to the cart sync so the next server upsert
        // stamps the cart with the customer id.
        CartState.SetCustomerToken(CustomerSession.AccessToken);

        // Checkout prefill moved into StorefrontCheckout (design D1): the catalog only
        // forwards the customer context as parameters when rendering the form.
    }

    // Session became authenticated mid-session (e.g. login on the accounts host, then
    // return to the storefront): pre-fill, rebind the cart, and re-sync so the server
    // cart gets stamped with the customer id — localStorage items survive untouched.
    private void OnCustomerSessionChanged()
    {
        ApplyAuthenticatedSession();
        if (CustomerSession.IsAuthenticated)
        {
            _ = SyncCartForCustomerAsync();
        }
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task SyncCartForCustomerAsync()
    {
        try
        {
            await CartState.SyncCartWithServer();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Post-login cart sync failed for storefront {Subdomain}", Subdomain);
        }
    }

    // Weight-based add flow (issue #263, task 2.2): "Agregar" on a Weight product opens
    // the quantity modal instead of adding directly; unit-based keeps one-click add.
    private StorefrontProductDto? weightModalProduct;

    // The one refusal notice for every add path here (the catalog card and the weight
    // modal confirm): same copy/tone as the POS refusal
    // ("Producto sin stock", bug-pos-scan-out-of-stock-silent-add), rendered as an
    // error toast — per spec-113 the visible toast is the single live-channel
    // announcer, so the refusal reaches the assertive channel without doubling the
    // per-line sync banners (those stay owned by server rejections,
    // storefront-cart-sync-feedback-117). The cart state owns the gate; these paths
    // only render its typed outcome.
    private const string OutOfStockMessage = "Producto sin stock";
    private const string AddedMessage = "Producto agregado al carrito";

    private void HandleAddClick(StorefrontProductDto product)
    {
        if (product.UnitType == Shared.Cart.CartItem.UnitTypeWeight)
        {
            // A weight modal opening blocked by availability (GetWeightMax pins at 0 —
            // nothing addable left after the cart's reservation) is an up-front refusal
            // that never reaches AddItem: Confirm is disabled for every possible draft,
            // so the state's own refusal-refresh cannot fire. The card's product DTO is
            // the freshest stock the catalog has seen for the product, so converge the
            // cart line's recorded snapshot here
            // (task-storefront-snapshot-upfront-paths): no line or an already-fresh
            // snapshot keeps it the pinned no-op. The whole mutation runs on the cart's
            // gate and cannot throw; the discard avoids blocking the click handler.
            // The unit path below needs no such call — its predicted refusal still
            // funnels into AddItem, whose refusal already corrects.
            if (GetWeightMax(product) <= 0)
            {
                _ = CartState.RefreshStockSnapshot(product);
            }

            weightModalProduct = product;
        }
        else
        {
            _ = HandleUnitAddAsync(product);
        }
    }

    // One-click unit add. The feedback decision is made BEFORE any toast, from the
    // same client-side inputs the cart state's gate will read (PredictAddOutcome
    // below), so a refused add — the fully-reserved product, the QA hunt's 4th
    // "Bagels" add — shows only the refusal notice and the success toast never
    // flashes (task-cart-optimistic-toast-on-rejected-add). The success toast keeps
    // its optimistic timing (it does not wait for the server round-trip, spec-113):
    // the gate's outcome is a pure function of the product DTO and the live cart
    // lines, so knowing it first costs no latency. The state's gate stays the single
    // owner of the verdict (bug-storefront-cart-additem-has-no-stock-gate) — this
    // pre-commit read only chooses the initial feedback, and #548's replace-on-
    // refusal remains as the backstop for the one window the prediction cannot
    // cover: an in-flight mutation re-serializing ahead of this add behind the
    // state's mutation gate.
    private async Task HandleUnitAddAsync(StorefrontProductDto product)
    {
        var predicted = PredictAddOutcome(product, CartItem.QuantityGridFor(product.UnitType));
        ShowAddOutcomeToast(predicted);

        var outcome = await CartState.AddItem(product);
        if (outcome != predicted)
        {
            // The gate disagreed with the pre-commit read (the cart changed behind
            // the gate between prediction and evaluation): correct the toast so the
            // screen states what actually happened, never a stale verdict.
            ShowAddOutcomeToast(outcome);
        }
    }

    // Pre-commit mirror of the cart state's own gate (StorefrontCartState.AddItem →
    // SellableStockFor): the same refusal predicate over the same inputs — the
    // product DTO in hand and the live cart lines through the same
    // CartQuantityMath.SumQuantityFor sum the gate uses — so the predicted outcome
    // is exact, not a guess (it can only diverge if another mutation moves the cart
    // behind the state's gate in between, which the outcome correction handles).
    private CartAddOutcome PredictAddOutcome(StorefrontProductDto product, decimal quantity)
    {
        var sellable = Math.Max(0m, product.AvailableStock
            - CartQuantityMath.SumQuantityFor(CartState.Items, product.Id, product.UnitType));

        return !product.InStock || quantity <= 0 || quantity > sellable
            ? CartAddOutcome.OutOfStock
            : CartAddOutcome.Added;
    }

    // The one feedback toast for an add verdict: the success confirmation for
    // Added, the refusal notice (error styling, assertive semantics — spec-113)
    // for OutOfStock. Single-sourced so the unit-card path and the weight-modal
    // confirm can never word or style the same verdict differently.
    private void ShowAddOutcomeToast(CartAddOutcome outcome)
    {
        if (outcome == CartAddOutcome.OutOfStock)
        {
            ToastService.Show(OutOfStockMessage, ToastType.Error);
        }
        else
        {
            ToastService.Show(AddedMessage, ToastType.Success);
        }
    }

    private void CloseWeightModal()
    {
        weightModalProduct = null;
    }

    // Addable weight = available stock minus what is already in the cart for this
    // product. Storefront cart lines carry the weight in Quantity (no Weight column).
    private decimal GetWeightMax(StorefrontProductDto product)
    {
        var inCart = CartQuantityMath.SumQuantityFor(
            CartState.Items, product.Id, Shared.Cart.CartItem.UnitTypeWeight);

        return Math.Max(0, product.AvailableStock - inCart);
    }

    private async Task HandleWeightConfirmed(decimal weight)
    {
        var product = weightModalProduct;
        if (product is null || weight <= 0)
        {
            CloseWeightModal();
            return;
        }

        // AddItem(product, quantity) creates or merges the line with the exact entered
        // weight in a single sync/persist — no compensation arithmetic needed. The
        // modal's own MaxWeight/CanConfirm is the affordance pre-gate; the cart state
        // owns the gate, so a typed refusal here means the addable stock shrank after
        // the modal rendered (a sibling tab, a concurrent sale): surface the same
        // refusal notice as the unit path and keep the modal open — it re-renders
        // against the refreshed Disponible value and Confirm disables past it, so the
        // shopper can adjust instead of losing their draft.
        var outcome = await CartState.AddItem(product, weight);
        ShowAddOutcomeToast(outcome);
        if (outcome == CartAddOutcome.OutOfStock)
        {
            return;
        }

        CloseWeightModal();
    }

    // CartItem carries no category; look it up from the currently loaded product page
    // when possible, otherwise null falls back to name-only matching in ProductEmoji.
    // Passed into StorefrontCartAside as its CategoryLookup parameter (design D4).
    private string? GetCartLineCategory(Shared.Cart.CartItem item) =>
        DataPlane.Products.FirstOrDefault(p => p.Id == item.ProductId)?.CategoryName;

    // Checkout reveal is catalog state: the aside raises OnCheckout ("Finalizar
    // Compra") and the catalog flips the flag (design D1/D4).
    private void HandleCheckout()
    {
        showCheckoutForm = true;
    }

    // Filter-chip styles: both rendered states come from these constants so the
    // visual style and aria-pressed can never disagree (design D4).
    private const string activeChipClass = "rounded-full border border-primary bg-primary px-5 py-2.5 text-[0.9375rem] font-medium text-on-primary shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md";
    private const string idleChipClass = "rounded-full border border-outline-variant bg-surface-container-lowest px-5 py-2.5 text-[0.9375rem] font-medium text-on-surface-variant shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md hover:bg-surface-container-low";

    // ---- Zero-result empty state (bug-storefront-zero-result-search-no-message) ----

    // Longest search term shown verbatim in the empty-state copy; the QA repro
    // includes a 300-character query and the description must stay readable.
    private const int MaxShownSearchTermLength = 60;

    // The clear affordance only makes sense when a filter caused the emptiness —
    // a store with genuinely zero products has nothing to clear.
    private bool HasActiveCatalogFilter =>
        !string.IsNullOrWhiteSpace(DataPlane.SearchTerm) || DataPlane.SelectedCategoryId is not null;

    // Search-first wording (same precedence as ProductListAnnouncement,
    // task-issue-54): an active search reads as "no results", an unfiltered empty
    // store as "no products".
    private string ZeroResultTitle =>
        HasActiveCatalogFilter ? "No se encontraron productos" : "No hay productos disponibles";

    private string ZeroResultDescription
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DataPlane.SearchTerm))
            {
                var term = DataPlane.SearchTerm.Trim();
                if (term.Length > MaxShownSearchTermLength)
                {
                    term = term[..MaxShownSearchTermLength] + "…";
                }

                return $"No hay resultados para '{term}'. Intenta con otro término de búsqueda.";
            }

            return DataPlane.SelectedCategoryId is not null
                ? "Esta categoría no tiene productos. Explora el catálogo completo."
                : "Esta tienda aún no tiene productos publicados.";
        }
    }

    // The label names the filter being cleared, so a category-only zero result
    // does not offer a "clear search" action; both labels restore the default
    // catalog through DataPlane.ClearSearch.
    private string ClearSearchLabel =>
        string.IsNullOrWhiteSpace(DataPlane.SearchTerm) ? "Ver todos los productos" : "Limpiar búsqueda";

    private void HandleCheckoutCancelled()
    {
        showCheckoutForm = false;
    }

    // Checkout created an order (StorefrontCheckout child): forward upward — the
    // orchestrator stores the confirmation, persists the order token for the
    // payment-return flow, and keeps the payment preference result for the
    // confirmation screen's "Pagar Ahora" action.
    private Task ForwardOrderCreated(StorefrontCheckoutOrderCreated created) =>
        OnOrderCreated.InvokeAsync(created);

    protected override async Task OnParametersSetAsync()
    {
        // Subdomain change (task-issue-7): the component instance is reused across
        // same-template SPA navigations between the two storefront routes, so a changed
        // Subdomain must pass through a reload equivalent to the initial visit —
        // otherwise store branding, products, categories, filters and (never reset)
        // storeNotFound would leak from the previous store. Same-subdomain sets
        // (payment returns, ?page syncs, query re-bindings) never reload here.
        if (Subdomain != loadedSubdomain)
        {
            await ReloadForSubdomainAsync();
        }
    }

    public void Dispose()
    {
        // The data plane unsubscribes LocationChanged and tears down the debounce
        // and the request CTSs; order relative to the view-plane unsubscription
        // below is not observable (independent event sources).
        DataPlane?.Dispose();
        CustomerSession.OnChange -= OnCustomerSessionChanged;
    }
}
