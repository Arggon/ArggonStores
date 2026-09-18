using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Helpers;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Pages;

public partial class Storefront : IDisposable
{
    [Inject]
    private ILogger<Storefront> Logger { get; set; } = default!;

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

    [Inject]
    private IToastService ToastService { get; set; } = default!;

    // Nullable inject (same convention as StorefrontCartAside.TimeProvider):
    // production DI registers TimeProvider.System (Program.cs) and tests may
    // substitute a FakeTimeProvider; unset it falls back to the system clock.
    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Parameter]
    public string Subdomain { get; set; } = string.Empty;

    private PublicStoreDto? store;

    // Hero tagline fallback (issue #330, task-issue-68): the generic copy rendered
    // when the store carries no FooterMessage. Single-sourced here so the .razor
    // markup and the bUnit hero assertions (InternalsVisibleTo) reference the same
    // const and cannot drift apart.
    internal const string DefaultHeroTagline =
        "Directo del campo a tu mesa. Cada pieza seleccionada con cuidado para garantizar la mejor calidad y sabor.";

    // Store-configured currency symbol (design D4): from the loaded PublicStoreDto;
    // FormatMoney's overload falls back to "$" when null/whitespace.
    private string? CurrencySymbol => store?.CurrencySymbol;
    private List<StorefrontProductDto> products = new();
    private bool isLoadingProducts = true;

    private bool isRedirecting = false;
    private bool returningFromPayment = false;

    // Central accounts host links render only when configured (task 2.1): in dev the
    // accounts host runs separately (appsettings.Development.json `Accounts:BaseUrl`);
    // unset in an environment means the storefront hides them rather than guessing.
    private string? accountsBaseUrl;

    // Checkout form visibility is page state (revealed by "Finalizar Compra"); the
    // form itself (CheckoutFormModel, validation, focus, submit) moved into the
    // StorefrontCheckout child component (refactor-storefront-checkout-extraction,
    // design D1) — the page only receives the created order upward via EventCallback.
    private bool showCheckoutForm = false;

    private EcommerceOrderDto? orderConfirmation;
    private string? paymentPreferenceUrl;
    private string? productsLoadError;
    private string? checkoutError;

    // Store not-found state (openspec storefront-public-read-hardening, task 4.1,
    // design D4): a 404 from the products or categories call means the subdomain
    // does not resolve to an active store (uniform API contract), so the page swaps
    // the catalog area for the same "Tienda no encontrada" EmptyState that
    // StoreDetail.razor renders, instead of an empty grid that reads as a store
    // without products. Trigger is the result path: QueryCacheService surfaces an
    // exhausted fetch as QueryResult{IsError, StatusCode} (the HTTP status of the
    // last attempt). Sticky for the visit: the store-resolution outcome cannot
    // legitimately flip back, and only 404 maps here — transient failures keep
    // today's behavior.
    private bool storeNotFound;

    private string? paymentReturnOrderId;
    private string? paymentReturnStatus;

    // Payment-return binding (design D3): the two return params are bound from the
    // query string, so SPA navigations to the storefront route carrying them update
    // the parameters too — OnParametersSetAsync then picks the return up, not just
    // the initial full-page load.
    [SupplyParameterFromQuery(Name = "orderId")]
    public string? OrderIdQuery { get; set; }

    [SupplyParameterFromQuery(Name = "paymentStatus")]
    public string? PaymentStatusQuery { get; set; }

    // Once-per-return guard: the exact (orderId, paymentStatus) pair that has been
    // processed already never re-triggers the flow (re-renders, our own replace
    // navigation below, refreshes of the cleaned URL all pass through here again).
    private (string? OrderId, string? Status)? processedReturn;

    protected override void OnInitialized()
    {
        NavigationManager.LocationChanged += HandleLocationChanged;
        CustomerSession.OnChange += OnCustomerSessionChanged;
        ToastService.OnChange += HandleToastChanged;
    }

    // Subdomain currently loaded (task-issue-7): the two storefront routes
    // (`/storefront/{subdomain}` and `/marketplace/stores/{subdomain}`) reuse the same
    // component instance across same-template SPA navigations, so OnParametersSetAsync
    // compares the incoming Subdomain against this marker and forces a fresh visit
    // (ReloadForSubdomainAsync) whenever they differ. Set only after a load completes;
    // the very first OnParametersSetAsync runs after OnInitializedAsync finished
    // (Blazor awaits init before the first parameter-set callback), so it sees the
    // marker already current and stays out of the way.
    private string loadedSubdomain = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        // Mark the load cycle's subdomain BEFORE any await (task-issue-7): the clamp
        // path below (deep link beyond the last page) navigates via SyncPageToUrl
        // while this initialization is still in flight, and the renderer may re-enter
        // OnParametersSetAsync for that navigation — the marker must already be
        // current so the reload detection sees those parameter sets as belonging to
        // this same cycle instead of starting a spurious second load.
        loadedSubdomain = Subdomain;

        // URL page sync (pagination task 3.1): read the ?page= query param before the
        // first load so deep links land on the right page; out-of-range values are
        // clamped after the load reveals the real totalPages.
        var requestedPage = ReadPageFromUri();
        if (requestedPage != 1)
        {
            currentPage = requestedPage;
        }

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
            await Task.WhenAll(CartState.InitializeAsync(), LoadCategories(), LoadStore());
        }
        catch (OperationCanceledException)
        {
            // Disposal during init is expected and must not be logged as an error.
        }

        // Store-before-products ordering (design D1): LoadProducts stays strictly
        // after the WhenAll — the first render needs branding resolved for currency
        // formatting, and the announcement composed inside LoadProducts reads the
        // categories state the WhenAll produces.
        await LoadProducts();

        accountsBaseUrl = Configuration.GetValue<string?>("Accounts:BaseUrl");
        await CustomerSession.InitializeAsync();
        ApplyAuthenticatedSession();

        // Token hygiene (task sweep-stale-guest-order-tokens-from-localstorage):
        // every storefront boot drops envelope entries older than the retention
        // window, so tokens of abandoned pending-payment orders don't persist
        // forever. Failures are non-fatal — the page must still load.
        await SweepStaleOrderTokensAsync();
    }

    // Boot-time sweep of stale order tokens. The storage.js module is imported
    // dynamically — this predates the instance-scoped LocalStorage refactor (task
    // de-static-localstorage-module-cache-for-test-isolation) and stays on its own
    // import because LocalStorage does not wrap sweepStaleOrderTokens; unlike the
    // old static cache, this per-call import leaks nothing between tests. A null
    // module in Loose-mode test doubles means the sweep is a no-op. Unparsable
    // (legacy plain or corrupt) entries are left for the consumption path — see
    // OrderTokenStorage.
    private async Task SweepStaleOrderTokensAsync()
    {
        try
        {
            var module = await JSRuntime.InvokeAsync<IJSObjectReference>("import", "./js/storage.js");
            if (module is null)
            {
                return;
            }

            // sweepStaleOrderTokens returns the removed keys (string[]) — an
            // InvokeAsync<int> here threw an unmapped JsonException on every
            // storefront load (bug-storefront-crash-on-weight-entry-and-checkout).
            await module.InvokeAsync<string[]>(
                "sweepStaleOrderTokens",
                TimeSpan.FromDays(OrderTokenStorage.RetentionDays).TotalMilliseconds);
        }
        catch (JSException ex)
        {
            Logger.LogWarning(ex, "Order token sweep failed");
        }
        catch (JSDisconnectedException)
        {
            // Circuit/tab gone — nothing left to sweep.
        }
        catch (ObjectDisposedException)
        {
            // Disposed during the sweep — expected teardown race, not an error.
        }
    }

    // The store only feeds branding and is immutable for the visit, so it is
    // fetched exactly once per visit — from OnInitializedAsync, before the first
    // LoadProducts (which handles URL-sync page clamping that can re-invoke it
    // recursively). One of the three concurrent initial fetches (design D1).
    // Request-id guard (task-issue-7): a subdomain-change reload starts a newer
    // fetch; a slow response for the previous subdomain must never clobber the new
    // store's branding (same staleness policy as the products request id).
    private int storeRequestId;

    private async Task LoadStore()
    {
        var requestId = ++storeRequestId;
        try
        {
            var storeResult = await StoreService.GetPublicStoreAsync(Subdomain, disposeCts.Token);
            if (requestId != storeRequestId)
            {
                return;
            }
            if (storeResult.Data != null)
            {
                store = storeResult.Data;
            }
        }
        catch (OperationCanceledException)
        {
            // Cancellation during disposal is expected and must not be logged as an error.
        }
        catch (Exception ex)
        {
            // A store-load failure is logged and leaves the page without branding
            // (CurrencySymbol falls back to "$") while the catalog still loads —
            // tolerated degradation, same as the categories load.
            Logger.LogError(ex, "Error loading store for storefront {Subdomain}", Subdomain);
        }
    }

    // Payment-return processing (design D3): runs on every parameter set — the
    // initial load and every SPA navigation that changes the bound query params.
    protected override async Task OnParametersSetAsync()
    {
        // Subdomain change (task-issue-7): the component instance is reused across
        // same-template SPA navigations between the two storefront routes, so a changed
        // Subdomain must pass through a reload equivalent to the initial visit —
        // otherwise store branding, products, categories, filters and (never reset)
        // storeNotFound would leak from the previous store. The detection runs BEFORE
        // the payment-return early-return below: with no return params in the URL
        // (the common case) that guard would otherwise skip the whole parameter set.
        // Ordering vs payment-return: the reload completes first, then a URL carrying
        // a fresh return pair is processed against the new store's clean state — the
        // exact behavior of a full-page load of the same URL. Same-subdomain sets
        // (payment returns, ?page syncs, query re-bindings) never reload here.
        if (Subdomain != loadedSubdomain)
        {
            await ReloadForSubdomainAsync();
        }

        if (OrderIdQuery is null)
        {
            return;
        }

        // Bug-issue-66 (orphan orderId): a lone ?orderId=X without paymentStatus was
        // never a payment return — the gateway appends the pair together, so an
        // unpaired orderId only shows up in stale/shared/bookmarked URLs captured
        // mid-redirect. No payment state is set (no confirmation banner, no order
        // lookup): the orphan param is just stripped so the URL stays clean and
        // shareable. The replace navigation below is same-page for the products
        // load, so HandleLocationChanged skips it — no extra reload.
        if (PaymentStatusQuery is null)
        {
            StripPaymentReturnParamsFromUrl();
            return;
        }

        // Once-per-return guard: the exact (orderId, paymentStatus) pair that has
        // been processed already never re-triggers the flow (re-renders, our own
        // replace navigation below, refreshes of the cleaned URL all pass through
        // here again).
        if (processedReturn == (OrderIdQuery, PaymentStatusQuery))
        {
            return;
        }

        processedReturn = (OrderIdQuery, PaymentStatusQuery);
        paymentReturnOrderId = OrderIdQuery;
        paymentReturnStatus = PaymentStatusQuery;
        returningFromPayment = true;

        try
        {
            if (Guid.TryParse(paymentReturnOrderId, out var orderId))
            {
                var tokenKey = $"order_token_{orderId}";
                var storedToken = await JSRuntime.InvokeAsync<string>("localStorage.getItem", tokenKey);
                // Envelope-aware read (task sweep-stale-guest-order-tokens-from-
                // localstorage): entries written after the sweep landed are JSON
                // envelopes {token, createdAt}; pre-sweep entries are the bare token.
                var savedToken = OrderTokenStorage.ExtractToken(storedToken);
                if (!string.IsNullOrEmpty(savedToken))
                {
                    var orderResult = await StorefrontService.GetOrderStatusAsync(savedToken);
                    if (orderResult.Data != null)
                    {
                        orderConfirmation = orderResult.Data;
                        paymentReturnStatus = orderResult.Data.PaymentStatus?.ToLowerInvariant() ?? paymentReturnStatus;

                        // Issue #64 token hygiene: once the return lookup resolved the
                        // order and its payment reached a terminal state, the stored
                        // token has no future consumer — "Pagar Ahora" retries use the
                        // in-memory OrderToken — so remove the credential from
                        // localStorage instead of accumulating valid order tokens in
                        // the browser. Non-terminal orders (pending/authorized) keep
                        // the token: the post-payment return of this same order still
                        // needs it for the status lookup above.
                        if (IsTerminalPaymentStatus(paymentReturnStatus))
                        {
                            await JSRuntime.InvokeVoidAsync("localStorage.removeItem", tokenKey);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error fetching order status");
        }

        // Strip the return params from the URL (keeping e.g. ?page) so a refresh or
        // re-initialization cannot re-process the payment return. The in-memory
        // display fields are kept so the confirmation stays visible.
        StripPaymentReturnParamsFromUrl();
    }

    // Fresh-visit reload for a changed subdomain (task-issue-7): mirrors
    // OnInitializedAsync's shape — cart re-initialization, store + categories in
    // parallel, then products — preceded by a synchronous reset of every piece of
    // per-store state, so nothing from the previous storefront can survive into the
    // new one (storeNotFound included: a navigation from a not-found store to a valid
    // one must render the catalog again).
    //
    // Cancellation/staleness reuses the existing patterns: a pending debounced search
    // is cancelled so it cannot fire a stale load for the previous subdomain, and
    // LoadProducts/LocateStore/LoadCategories discard superseded responses via their
    // request-id guards (products additionally cancels its in-flight CTS at entry —
    // WASM fetches are not abortable, so the sequence guard is the real protection).
    // Supersession checks after each await make an interleaved second reload (rapid
    // A→B→C navigation) abandon this one instead of racing its state writes.
    private async Task ReloadForSubdomainAsync()
    {
        var targetSubdomain = Subdomain;

        searchDebounceCts?.Cancel();
        searchDebounceCts?.Dispose();
        searchDebounceCts = null;
        searchDebounceTask = null;

        // Per-store reset — a changed subdomain is a new store visit. Read the page
        // from the new URL like a deep link (same semantics as the initial load).
        store = null;
        products = new();
        categories = new();
        isLoadingProducts = true;
        storeNotFound = false;
        productsLoadError = null;
        productListAnnouncement = string.Empty;
        searchTerm = "";
        selectedCategoryId = null;
        currentPage = ReadPageFromUri();
        totalPages = 1;
        weightModalProduct = null;
        showCheckoutForm = false;
        isRedirecting = false;
        orderConfirmation = null;
        paymentPreferenceUrl = null;
        checkoutError = null;
        paymentReturnOrderId = null;
        paymentReturnStatus = null;
        returningFromPayment = false;
        processedReturn = null;

        // Cart display state: SetSubdomain + InitializeAsync is the documented
        // re-initialization contract — the state reloads the new tenant's storage key
        // and drops the previous storefront's lines/identity inside its mutation gate.
        CartState.SetSubdomain(targetSubdomain);
        await CartState.InitializeAsync();
        if (targetSubdomain != Subdomain)
        {
            return;
        }

        try
        {
            await Task.WhenAll(LoadCategories(), LoadStore());
        }
        catch (OperationCanceledException)
        {
            // Disposal during the reload is expected and must not be logged as an error.
        }

        if (targetSubdomain != Subdomain)
        {
            return;
        }

        await LoadProducts();

        if (targetSubdomain == Subdomain)
        {
            loadedSubdomain = targetSubdomain;
        }
    }

    // Shared URL cleanup for both payment-return branches (bug-issue-66): drops
    // orderId/paymentStatus from the query string (keeping e.g. ?page) and
    // re-navigates with replace-state semantics — no new history entry.
    private void StripPaymentReturnParamsFromUrl()
    {
        var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
        var query = QueryHelpers.ParseQuery(uri.Query);
        var remainingParams = query
            .Where(kvp => kvp.Key is not ("orderId" or "paymentStatus"))
            .ToDictionary(kvp => kvp.Key, kvp => (string?)kvp.Value.ToString());
        var cleanUrl = QueryHelpers.AddQueryString(uri.GetLeftPart(UriPartial.Path), remainingParams);
        if (cleanUrl != NavigationManager.Uri)
        {
            NavigationManager.NavigateTo(cleanUrl, forceLoad: false, replace: true);
        }
    }

    // Issue #64: payment statuses that end the order's payment lifecycle. The API
    // serializes the PaymentStatus enum with ToString(), so comparisons are
    // case-insensitive names. ("success" is the MercadoPago return param spelling.)
    private static bool IsTerminalPaymentStatus(string? paymentStatus) =>
        paymentStatus is "paid" or "success" or "failed" or "refunded" or "cancelled";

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

        // Checkout prefill moved into StorefrontCheckout (design D1): the page only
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

    private void HandleAddClick(StorefrontProductDto product)
    {
        if (product.UnitType == Shared.Cart.CartItem.UnitTypeWeight)
        {
            weightModalProduct = product;
        }
        else
        {
            _ = CartState.AddItem(product);
            // Toast confirms the optimistic local add immediately (design D4); it does
            // not wait for the server sync. The toast element is the single
            // live-channel announcer for this feedback.
            ToastService.Show("Producto agregado al carrito", ToastType.Success);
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
        // weight in a single sync/persist — no compensation arithmetic needed.
        await CartState.AddItem(product, weight);

        ToastService.Show("Producto agregado al carrito", ToastType.Success);
        CloseWeightModal();
    }

    private async Task LoadProducts()
    {
        // Cancel any in-flight load and start a fresh linked CTS for this request.
        productsCts?.Cancel();
        productsCts?.Dispose();
        productsCts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        var requestId = ++productsRequestId;

        try
        {
            isLoadingProducts = true;
            productsLoadError = null;
            var productResponse = await StorefrontService.GetStorefrontProductsAsync(Subdomain, searchTerm, currentPage, pageSize, selectedCategoryId, productsCts.Token);
            if (requestId != productsRequestId)
            {
                // A newer load superseded this one (rapid page/search/category change);
                // discard the stale response instead of clobbering the UI.
                return;
            }
            // Store not-found via the result path (primary trigger): the query cache
            // never re-throws past its retry loop — a failed fetch arrives as
            // IsError with the last attempt's HTTP status. Only a 404 (uniform store
            // contract) maps to the not-found state; any other failure keeps
            // today's degraded rendering.
            if (productResponse.IsError && productResponse.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {
                storeNotFound = true;
            }
            if (productResponse.Data != null)
            {
                // Deep links beyond the last page (task 3.1): once the real total is
                // known, clamp and reload the clamped page. The recursive call
                // supersedes this request id, so the outer finally won't clear the
                // loading flag early and no further clamping can loop.
                if (currentPage > productResponse.Data.TotalPages && productResponse.Data.TotalPages >= 1)
                {
                    currentPage = productResponse.Data.TotalPages;
                    SyncPageToUrl();
                    await LoadProducts();
                    return;
                }

                products = productResponse.Data.Items.ToList();
                totalPages = productResponse.Data.TotalPages;
            }
            // Wording selection (search/category/all/defensive fallback) and
            // pluralization live in the pure helper (task-issue-10), unit-tested
            // without bUnit; the load only feeds it the current state.
            productListAnnouncement = ProductListAnnouncement.BuildProductListAnnouncement(
                products.Count, searchTerm, selectedCategoryId, categories);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by a newer load or by disposal: not an error, leave the UI as-is.
            return;
        }
        catch (Exception ex)
        {
            // The UI already shows a generic message; log the detail so it reaches diagnostics.
            Logger.LogError(ex, "Error loading products for storefront {Subdomain}", Subdomain);
            productsLoadError = "No se pudieron cargar los productos. Intenta de nuevo más tarde.";
        }
        finally
        {
            if (requestId == productsRequestId)
            {
                isLoadingProducts = false;
                // LocationChanged (back/forward) is a plain .NET event: no automatic
                // re-render like UI event handlers, so refresh the grid explicitly.
                // Disposal cancels the in-flight load while it is still the current
                // request; re-rendering a disposed component throws, so guard it.
                try
                {
                    StateHasChanged();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    // Category chips (task 4.1): categories load once at startup; a failure leaves the
    // list empty (no chips) while the page keeps working — same tolerated-degradation
    // pattern as the payment-preference fetch above. Chips are toggle buttons whose
    // aria-pressed and classes both derive from selectedCategoryId (design D4).
    // Request-id guard (task-issue-7): same supersession policy as LoadStore — a
    // response (or a 404 flipping storeNotFound) from the previous subdomain must
    // never land after the reload for the new one has started.
    private int categoriesRequestId;

    private async Task LoadCategories()
    {
        var requestId = ++categoriesRequestId;
        try
        {
            var categoriesResult = await StorefrontService.GetStorefrontCategoriesAsync(Subdomain);
            if (requestId != categoriesRequestId)
            {
                return;
            }
            // Same uniform store contract as the products load, via the result path:
            // a categories 404 (IsError + StatusCode) also means the store does not
            // resolve, so the not-found flag flips here too (the spec triggers on
            // either request). Any other failure keeps the tolerated-degradation
            // path below — valid store keeps all products without chips (design D4).
            if (categoriesResult.IsError && categoriesResult.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {
                storeNotFound = true;
            }
            if (categoriesResult.Data != null)
            {
                categories = categoriesResult.Data;
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Error loading categories for storefront {Subdomain}", Subdomain);
        }
    }

    private Task SelectCategory(Guid categoryId)
    {
        selectedCategoryId = categoryId;
        currentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    private Task ClearCategoryFilter()
    {
        selectedCategoryId = null;
        currentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    // Filter-chip styles: both rendered states come from these constants so the
    // visual style and aria-pressed can never disagree (design D4).
    private const string activeChipClass = "rounded-full border border-primary bg-primary px-5 py-2.5 text-[0.9375rem] font-medium text-on-primary shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md";
    private const string idleChipClass = "rounded-full border border-outline-variant bg-surface-container-lowest px-5 py-2.5 text-[0.9375rem] font-medium text-on-surface-variant shadow-sm transition-all duration-300 hover:-translate-y-0.5 hover:shadow-md hover:bg-surface-container-low";

    private void HandleSearchInput(ChangeEventArgs e)
    {
        searchTerm = e.Value?.ToString() ?? "";
        currentPage = 1;
        // The debounced load still comes from the search debounce (task-issue-56);
        // sync the URL now so the address bar never shows a stale ?page=N once the
        // search settles.
        SyncPageToUrl();
        ScheduleDebouncedSearchLoad();
    }

    // Search debounce (task-issue-56, replacing the System.Timers.Timer): each
    // keystroke cancels the previous pending delay and starts a new one, so the
    // load fires only after the full quiet period. The delay runs through the
    // injected TimeProvider (Task.Delay(TimeSpan, TimeProvider, CancellationToken))
    // so tests drive it deterministically with a FakeTimeProvider instead of
    // waiting out a real 500 ms timer. Each pending delay is linked to disposeCts,
    // so disposal mid-debounce cancels it and no fetch (or post-dispose state
    // write) can happen afterwards.
    private static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(500);
    private CancellationTokenSource? searchDebounceCts;
    private Task? searchDebounceTask;

    // Test seam (bug-debouncedsearch-bunit-test-is-flaky-under-load): awaiting this
    // task deterministically drives the asynchronous Task.Delay continuation and the
    // subsequent InvokeAsync(LoadProducts) to quiescence — no wall-clock polling,
    // which raced the thread pool under full-suite parallel load. Same convention as
    // the other InternalsVisibleTo test exposures in Services/.
    internal Task? SearchDebounceTaskForTests => searchDebounceTask;

    private void ScheduleDebouncedSearchLoad()
    {
        searchDebounceCts?.Cancel();
        searchDebounceCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        searchDebounceCts = cts;
        searchDebounceTask = RunDebouncedSearchLoadAsync(cts);
    }

    private async Task RunDebouncedSearchLoadAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(SearchDebounce, TimeProvider ?? TimeProvider.System, cts.Token);
            await InvokeAsync(LoadProducts);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke or by disposal — expected, no fetch.
        }
    }

    // CartItem carries no category; look it up from the currently loaded product page
    // when possible, otherwise null falls back to name-only matching in ProductEmoji.
    // Passed into StorefrontCartAside as its CategoryLookup parameter (design D4).
    private string? GetCartLineCategory(Shared.Cart.CartItem item) =>
        products.FirstOrDefault(p => p.Id == item.ProductId)?.CategoryName;

    // Toast host state (task 3.1): the toast's Sequence remounts Toast.razor on
    // rapid successive adds so the entrance animation restarts (design D5).
    // Dismissal is owned by ToastService's auto-dismiss timer (design D2); the
    // component's close button routes back through the service via
    // HandleToastClose, which only dismisses when the closing instance is still
    // the current one — a manual close can overlap the ~300ms exit animation with
    // a new Show, and the stale OnClose must not kill the new toast.
    private long toastSequence;

    private void HandleToastChanged()
    {
        if (ToastService.Current is { } toast)
        {
            toastSequence = toast.Sequence;
        }

        // The toast element itself is the single live-channel announcer (OpenSpec
        // update-toast-a11y-and-cleanup); the cart live region in StorefrontCartAside
        // announces cart state only and never mirrors this text.
        _ = InvokeAsync(StateHasChanged);
    }

    private void HandleToastClose()
    {
        // Staleness policy lives in the service: only dismiss if this instance is
        // still the current toast (a new Show may have replaced it mid-animation).
        if (ToastService.Current is { } toast && ToastService.IsCurrent(toast))
        {
            ToastService.Dismiss();
        }
    }

    // Product-list live region (task 4.2): filled after each LoadProducts so filter
    // changes are announced politely without moving focus.
    private string productListAnnouncement = string.Empty;

    // Checkout reveal is page state: the aside raises OnCheckout ("Finalizar
    // Compra") and the page flips the flag (design D1/D4).
    private void HandleCheckout()
    {
        showCheckoutForm = true;
    }

    private void HandleCheckoutCancelled()
    {
        showCheckoutForm = false;
    }

    private string searchTerm = "";
    private Guid? selectedCategoryId;
    private List<StorefrontCategoryDto> categories = new();
    private int currentPage = 1;
    private int pageSize = 24;
    private int totalPages = 1;

    // Request cancellation + staleness (pagination tasks 2.1/2.2): each LoadProducts
    // gets its own CTS linked to the dispose CTS; a new load cancels the previous one.
    // Because WASM fetches are not abortable, the sequence guard below is what actually
    // keeps stale results out of the UI (design decisions 4 and 5).
    private int productsRequestId;
    private CancellationTokenSource? productsCts;
    private readonly CancellationTokenSource disposeCts = new();

    // URL sync (pagination tasks 3.1/3.2): `page` is the only query param the component
    // owns (search/category are component state per design D3). HandleLocationChanged
    // skips when the parsed page equals the current one — that covers our own
    // replace-navigation from SyncPageToUrl, so back/forward are the only events that
    // trigger a reload from here.
    private void HandleLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var page = ReadPageFromUri();
        if (page == currentPage)
        {
            return;
        }

        currentPage = page;
        _ = InvokeAsync(LoadProducts);
    }

    private int ReadPageFromUri()
    {
        var query = new Uri(NavigationManager.Uri).Query;
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0 || pair[..separator] != "page")
            {
                continue;
            }

            // Anything non-numeric, zero, or negative falls back to page 1.
            return int.TryParse(pair[(separator + 1)..], out var page) && page >= 1 ? page : 1;
        }

        return 1;
    }

    private void SyncPageToUrl(bool replace = true)
    {
        var uri = new Uri(NavigationManager.Uri);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (currentPage <= 1)
        {
            query.Remove("page");
        }
        else
        {
            query["page"] = currentPage.ToString();
        }

        var newQuery = query.ToString();
        var target = uri.GetLeftPart(UriPartial.Path)
            + (string.IsNullOrEmpty(newQuery) ? string.Empty : "?" + newQuery)
            + uri.Fragment;
        // User-driven page changes push a history entry so the browser back button
        // restores the previous page; programmatic syncs (search/category reset,
        // out-of-range clamp) replace to avoid polluting history.
        NavigationManager.NavigateTo(target, forceLoad: false, replace: replace);
    }

    // Single entry point for pagination controls: one URL update (history push) +
    // one LoadProducts — the LocationChanged handler sees the same page and stays
    // out of the way, so the load never happens twice.
    private async Task ChangePage(int page)
    {
        // Upper clamp mirrors StoreSearch.ChangePageAsync: don't rely solely on the
        // disabled state of the Next button (totalPages may have changed since render).
        var clamped = Math.Clamp(page, 1, Math.Max(1, totalPages));
        if (clamped == currentPage)
        {
            return;
        }

        currentPage = clamped;
        SyncPageToUrl(replace: false);
        await LoadProducts();
    }

    /// <summary>
    /// Receives the order created by the StorefrontCheckout child component: stores
    /// the confirmation, persists the order token for the payment-return flow, and
    /// keeps the payment preference result (init_point or its error) for the
    /// confirmation screen's "Pagar Ahora" action.
    /// </summary>
    private async Task HandleOrderCreated(StorefrontCheckoutOrderCreated created)
    {
        orderConfirmation = created.Order;

        if (!string.IsNullOrEmpty(created.Order.OrderToken))
        {
            try
            {
                // Envelope shape (task sweep-stale-guest-order-tokens-from-
                // localstorage): {token, createdAt} lets the boot sweep drop
                // tokens of orders the shopper never returns to, without touching
                // tokens still inside the payment-retry window.
                await JSRuntime.InvokeVoidAsync(
                    "localStorage.setItem",
                    $"order_token_{created.Order.Id}",
                    OrderTokenStorage.ToStorageValue(created.Order.OrderToken, TimeProvider.GetUtcNow()));
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Error saving order token for order {OrderId}", created.Order.Id);
            }
        }

        checkoutError = created.PreferenceError;
        paymentPreferenceUrl = created.InitPoint;
    }

    private async Task HandlePayNow()
    {
        if (orderConfirmation == null) return;
        checkoutError = null;
        isRedirecting = true;

        try
        {
            // Reuse the link obtained at checkout when available; only pay-per-click
            // retries (expired link) hit the API again.
            if (string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                var token = orderConfirmation.OrderToken;
                var response = await StorefrontService.CreatePaymentPreferenceAsync(orderConfirmation.Id, token);
                paymentPreferenceUrl = response.InitPoint;
            }

            if (!string.IsNullOrEmpty(paymentPreferenceUrl))
            {
                // Defense in depth (task-issue-42): never navigate to an init_point
                // whose host is not an allowlisted MercadoPago checkout host.
                if (!PaymentRedirectValidator.IsAllowedInitPoint(paymentPreferenceUrl))
                {
                    checkoutError = "El link de pago recibido no es válido. Intenta nuevamente.";
                    Logger.LogWarning(
                        "Rejected payment redirect to non-allowlisted host for order {OrderId}",
                        orderConfirmation.Id);
                    isRedirecting = false;
                    return;
                }

                NavigationManager.NavigateTo(paymentPreferenceUrl, forceLoad: true);
            }
            else
            {
                checkoutError = "No se pudo obtener el link de pago.";
                isRedirecting = false;
            }
        }
        catch (Exception ex)
        {
            checkoutError = "Error inesperado al iniciar el pago.";
            Logger.LogWarning(ex, "Error starting payment for order {OrderId}", orderConfirmation.Id);
            isRedirecting = false;
        }
    }

    private async Task ResetStore()
    {
        orderConfirmation = null;
        paymentPreferenceUrl = null;
        paymentReturnOrderId = null;
        paymentReturnStatus = null;
        returningFromPayment = false;
        // Deliberately no identity reset here (OpenSpec 241 task 3.1): ResetStore stays on
        // the same subdomain, so a retained cart id (from a failed delete) retries the
        // delete against the same store on the next empty-cart sync — the desired outcome.
        // A cross-store mismatch would surface as a scoped 404, which the sync already
        // treats as a confirmed delete and releases the identity.
        await CartState.ClearCart();
        NavigationManager.NavigateTo(AppRoutes.MarketplaceStore(Subdomain), forceLoad: false);
    }

    public void Dispose()
    {
        NavigationManager.LocationChanged -= HandleLocationChanged;
        CustomerSession.OnChange -= OnCustomerSessionChanged;
        ToastService.OnChange -= HandleToastChanged;
        // Cancel any pending debounced search load before tearing down disposeCts —
        // the linked delay must observe cancellation, never a disposed source.
        searchDebounceCts?.Cancel();
        searchDebounceCts?.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
        productsCts?.Dispose();
    }
}
