using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Data plane of <see cref="StorefrontCatalog"/> (spec
/// inventory-component-decomposition-056, task task-split-storefront-catalog-data-plane):
/// catalog data loading (store branding, categories, products), pagination with
/// <c>?page</c> URL sync, search/debounce, category filters, and the
/// request-staleness guards. All state changes land here; the component reads the
/// properties below to render and forwards user intent (search, filters, pager).
/// Extracted verbatim from <c>StorefrontCatalog.razor.cs</c> — no behavioral
/// change; the storefront bUnit suite is the contract.
/// </summary>
/// <remarks>
/// This is a component-owned helper (the <see cref="SearchDebounceScheduler"/>
/// pattern), NOT a DI-registered state container: the catalog component instance is
/// the unit of per-visit state — a fresh visit means a fresh catalog with fresh
/// staleness guards, and <c>Dispose</c> must cascade with the component's (the
/// debounce/disposal semantics are pinned by tests that dispose the component and
/// assert no fetch follows). A container-managed lifetime would share that state
/// across component instances instead. Consequently it takes its collaborators
/// through the constructor: the services and the live <c>Subdomain</c> parameter
/// (via <paramref name="subdomain"/>, so supersession checks observe parameter
/// updates that land mid-load exactly as when this code lived on the component),
/// plus the component's render plumbing (<paramref name="stateChanged"/> — called
/// at exactly the points <c>StateHasChanged</c> was called before;
/// <paramref name="invokeAsync"/> — dispatcher scheduling for LocationChanged- and
/// debounce-triggered loads; <paramref name="storeLoaded"/> — the store-branding
/// callback the orchestrator listens on).
/// </remarks>
public sealed class StorefrontCatalogDataPlane : IDisposable
{
    private readonly IMarketplaceClientService _storeService;
    private readonly IStorefrontService _storefrontService;
    private readonly NavigationManager _navigationManager;
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Func<string> _subdomain;
    private readonly Action _stateChanged;
    private readonly Func<Func<Task>, Task> _invokeAsync;
    private readonly Func<PublicStoreDto, Task> _storeLoaded;

    public StorefrontCatalogDataPlane(
        IMarketplaceClientService storeService,
        IStorefrontService storefrontService,
        NavigationManager navigationManager,
        ILogger logger,
        TimeProvider timeProvider,
        Func<string> subdomain,
        Action stateChanged,
        Func<Func<Task>, Task> invokeAsync,
        Func<PublicStoreDto, Task> storeLoaded)
    {
        _storeService = storeService;
        _storefrontService = storefrontService;
        _navigationManager = navigationManager;
        _logger = logger;
        _timeProvider = timeProvider;
        _subdomain = subdomain;
        _stateChanged = stateChanged;
        _invokeAsync = invokeAsync;
        _storeLoaded = storeLoaded;
        _navigationManager.LocationChanged += HandleLocationChanged;
        searchDebounce = SearchDebounceScheduler.LinkedTo(disposeCts, () => _invokeAsync(LoadProducts));
    }

    // ---- View state: read by the StorefrontCatalog markup after each load ----

    // The store only feeds branding and is immutable for the visit, so it is
    // fetched exactly once per visit — from OnInitializedAsync, before the first
    // LoadProducts (which handles URL-sync page clamping that can re-invoke it
    // recursively). One of the three concurrent initial fetches (design D1).
    // Request-id guard (task-issue-7): a subdomain-change reload starts a newer
    // fetch; a slow response for the previous subdomain must never clobber the new
    // store's branding (same staleness policy as the products request id).
    private int storeRequestId;

    public PublicStoreDto? Store { get; private set; }

    public List<StorefrontProductDto> Products { get; private set; } = new();
    public bool IsLoadingProducts { get; private set; } = true;

    public string? ProductsLoadError { get; private set; }

    // Failed-load gate (bug-storefront-zero-result-search-no-message, then
    // task-storefront-queryresult-blank-grid): a QueryResult failure (e.g. a 500
    // surfaced by the query cache after its retries) carries no exception, so
    // ProductsLoadError stays null — this flag drives the recoverable error state
    // (message + "Reintentar" re-running LoadProducts) instead of the old blank-grid
    // rendering, and keeps the zero-result empty state off so it can never claim a
    // store has no products when the request actually failed. The exception path
    // sets ProductsLoadError instead, which gates the empty state through the markup
    // branch order. A 404 flips StoreNotFound and replaces the whole catalog area,
    // so the flag is irrelevant there.
    public bool ProductsLoadFailed { get; private set; }

    // Store not-found state (openspec storefront-public-read-hardening, task 4.1,
    // design D4): a 404 from the products or categories call means the subdomain
    // does not resolve to an active store (uniform API contract), so the page swaps
    // the catalog area for the same "Tienda no encontrada" EmptyState that
    // StoreDetail.razor renders, instead of an empty grid that reads as a store
    // without products. Trigger is the result path: QueryCacheService surfaces an
    // exhausted fetch as QueryResult{IsError, StatusCode} (the HTTP status of the
    // last attempt). Sticky for the visit: the store-resolution outcome cannot
    // legitimately flip back, and only 404 maps here — transient failures keep
    // the recoverable error state (ProductsLoadFailed) instead.
    public bool StoreNotFound { get; private set; }

    public List<StorefrontCategoryDto> Categories { get; private set; } = new();

    public string SearchTerm { get; private set; } = "";
    public Guid? SelectedCategoryId { get; private set; }
    public int CurrentPage { get; private set; } = 1;
    public int TotalPages { get; private set; } = 1;

    // Product-list live region (task 4.2): filled after each LoadProducts so filter
    // changes are announced politely without moving focus.
    public string ProductListAnnouncement { get; private set; } = string.Empty;

    // Test seam (bug-debouncedsearch-bunit-test-is-flaky-under-load): awaiting the
    // pending task deterministically drives the asynchronous Task.Delay continuation
    // and the subsequent InvokeAsync(LoadProducts) to quiescence — no wall-clock
    // polling, which raced the thread pool under full-suite parallel load. Surfaced
    // through StorefrontCatalog, the access point the tests already hold.
    internal Task? SearchDebounceTaskForTests => searchDebounce.PendingLoad;

    // ---- Boot ----

    // URL page sync (pagination task 3.1): read the ?page= query param before the
    // first load so deep links land on the right page; out-of-range values are
    // clamped after the load reveals the real totalPages.
    public void SeedPageFromUrl() => CurrentPage = ReadPageFromUri();

    // One of the three concurrent initial fetches (design D1): categories and the
    // store fetch are mutually independent, so they run concurrently. The
    // OperationCanceledException catch is defensive: neither member surfaces OCE
    // today (only LoadStore consumes disposeCts.Token and it self-catches), but a
    // future member might.
    public async Task LoadReferenceData()
    {
        try
        {
            await Task.WhenAll(LoadCategories(), LoadStore());
        }
        catch (OperationCanceledException)
        {
            // Disposal during init is expected and must not be logged as an error.
        }
    }

    // ---- Loads ----

    private async Task LoadStore()
    {
        var requestId = ++storeRequestId;
        try
        {
            var storeResult = await _storeService.GetPublicStoreAsync(_subdomain(), disposeCts.Token);
            if (requestId != storeRequestId)
            {
                return;
            }
            if (storeResult.Data != null)
            {
                Store = storeResult.Data;

                // The orchestrator keeps its own copy for the order-confirmation
                // view; raising it here preserves the pre-extraction timing where
                // the shared field was populated by this same background load
                // (including on payment-return deep links, while the catalog view
                // is not rendered).
                await _storeLoaded(Store);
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
            _logger.LogError(ex, "Error loading store for storefront {Subdomain}", _subdomain());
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
            var categoriesResult = await _storefrontService.GetStorefrontCategoriesAsync(_subdomain());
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
                StoreNotFound = true;
            }
            if (categoriesResult.Data != null)
            {
                Categories = categoriesResult.Data;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error loading categories for storefront {Subdomain}", _subdomain());
        }
    }

    // Request cancellation + staleness (pagination tasks 2.1/2.2): each LoadProducts
    // gets its own CTS linked to the dispose CTS; a new load cancels the previous one.
    // Because WASM fetches are not abortable, the sequence guard below is what actually
    // keeps stale results out of the UI (design decisions 4 and 5).
    private int productsRequestId;
    private CancellationTokenSource? productsCts;

    // Request cancellation + staleness (pagination tasks 2.1/2.2): each LoadProducts
    // gets its own CTS linked to the dispose CTS; a new load cancels the previous one.
    // Declared before the search scheduler, whose pending delays link to it.
    private readonly CancellationTokenSource disposeCts = new();

    // Search debounce (task-issue-56): the shared scheduler replaces the per-file
    // timer/CTS plumbing (task-replace-remaining-systemtimerstimer-debounces);
    // each pending delay is linked to disposeCts, so disposal mid-debounce cancels
    // it and no fetch (or post-dispose state write) can happen afterwards. Built
    // in the constructor because field initializers cannot reference this.disposeCts.
    private readonly SearchDebounceScheduler searchDebounce;

    public async Task LoadProducts()
    {
        // Cancel any in-flight load and start a fresh linked CTS for this request.
        productsCts?.Cancel();
        productsCts?.Dispose();
        productsCts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        var requestId = ++productsRequestId;

        try
        {
            IsLoadingProducts = true;
            ProductsLoadError = null;
            ProductsLoadFailed = false;
            var productResponse = await _storefrontService.GetStorefrontProductsAsync(_subdomain(), SearchTerm, CurrentPage, pageSize, SelectedCategoryId, productsCts.Token);
            if (requestId != productsRequestId)
            {
                // A newer load superseded this one (rapid page/search/category change);
                // discard the stale response instead of clobbering the UI.
                return;
            }
            // Store not-found via the result path (primary trigger): the query cache
            // never re-throws past its retry loop — a failed fetch arrives as
            // IsError with the last attempt's HTTP status. Only a 404 (uniform store
            // contract) maps to the not-found state; any other failure surfaces the
            // recoverable error state via ProductsLoadFailed.
            if (productResponse.IsError && productResponse.StatusCode == (int)System.Net.HttpStatusCode.NotFound)
            {
                StoreNotFound = true;
            }
            // Zero-result empty state gate: any non-404 result failure marks the load
            // as failed so the empty state (which renders only on successful loads)
            // stays off — see the property remarks above.
            ProductsLoadFailed = productResponse.IsError;
            if (productResponse.Data != null)
            {
                // Deep links beyond the last page (task 3.1): once the real total is
                // known, clamp and reload the clamped page. The recursive call
                // supersedes this request id, so the outer finally won't clear the
                // loading flag early and no further clamping can loop.
                if (CurrentPage > productResponse.Data.TotalPages && productResponse.Data.TotalPages >= 1)
                {
                    CurrentPage = productResponse.Data.TotalPages;
                    SyncPageToUrl();
                    await LoadProducts();
                    return;
                }

                Products = productResponse.Data.Items.ToList();
                TotalPages = productResponse.Data.TotalPages;
            }
            // Wording selection (search/category/all/defensive fallback) and
            // pluralization live in the pure helper (task-issue-10), unit-tested
            // without bUnit; the load only feeds it the current state. (Fully
            // qualified: the ProductListAnnouncement property above shadows the
            // helper's class name inside this file.)
            ProductListAnnouncement = ArggonStores.Web.Helpers.ProductListAnnouncement.BuildProductListAnnouncement(
                Products.Count, SearchTerm, SelectedCategoryId, Categories);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by a newer load or by disposal: not an error, leave the UI as-is.
            return;
        }
        catch (Exception ex)
        {
            // The UI already shows a generic message; log the detail so it reaches diagnostics.
            _logger.LogError(ex, "Error loading products for storefront {Subdomain}", _subdomain());
            ProductsLoadError = "No se pudieron cargar los productos. Intenta de nuevo más tarde.";
        }
        finally
        {
            if (requestId == productsRequestId)
            {
                IsLoadingProducts = false;
                // LocationChanged (back/forward) is a plain .NET event: no automatic
                // re-render like UI event handlers, so refresh the grid explicitly.
                // Disposal cancels the in-flight load while it is still the current
                // request; re-rendering a disposed component throws, so guard it.
                try
                {
                    _stateChanged();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }

    private const int pageSize = 24;

    // ---- Fresh-visit reset + reload (task-issue-7) ----

    // Per-store reset — a changed subdomain is a new store visit. Synchronous reset
    // of every piece of per-store data state, so nothing from the previous
    // storefront can survive into the new one (storeNotFound included: a navigation
    // from a not-found store to a valid one must render the catalog again). A
    // pending debounced search is cancelled first so it cannot fire a stale load
    // for the previous subdomain, and the page is read from the new URL like a
    // deep link (same semantics as the initial load).
    // (The order-confirmation/return fields are the orchestrator's and are reset by
    // the page's own subdomain-change handling; the catalog's view-plane state —
    // weight modal, checkout reveal — is reset by the component alongside this.)
    public void ResetForFreshVisit()
    {
        searchDebounce.CancelPendingLoad();

        Store = null;
        Products = new();
        Categories = new();
        IsLoadingProducts = true;
        StoreNotFound = false;
        ProductsLoadError = null;
        ProductsLoadFailed = false;
        ProductListAnnouncement = string.Empty;
        SearchTerm = "";
        SelectedCategoryId = null;
        CurrentPage = ReadPageFromUri();
        TotalPages = 1;
    }

    // The data-plane half of the fresh-visit reload (task-issue-7): mirrors the
    // initial boot's shape — store + categories in parallel, then products — with
    // the cart re-initialization and view-state reset performed by the component
    // between ResetForFreshVisit and this load. Cancellation/staleness reuses the
    // existing patterns: LoadProducts/LocateStore/LoadCategories discard superseded
    // responses via their request-id guards (products additionally cancels its
    // in-flight CTS at entry — WASM fetches are not abortable, so the sequence
    // guard is the real protection). Supersession checks after each await make an
    // interleaved second reload (rapid A→B→C navigation) abandon this one instead
    // of racing its state writes.
    public async Task ReloadCatalogForSubdomain(string targetSubdomain)
    {
        await LoadReferenceData();

        if (targetSubdomain != _subdomain())
        {
            return;
        }

        await LoadProducts();
    }

    // ---- Filters ----

    public Task SelectCategory(Guid categoryId)
    {
        SelectedCategoryId = categoryId;
        CurrentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    public Task ClearCategoryFilter()
    {
        SelectedCategoryId = null;
        CurrentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    // ---- Search ----

    public void HandleSearchInput(ChangeEventArgs e)
    {
        SearchTerm = e.Value?.ToString() ?? "";
        CurrentPage = 1;
        // The debounced load still comes from the search debounce (task-issue-56);
        // sync the URL now so the address bar never shows a stale ?page=N once the
        // search settles.
        SyncPageToUrl();
        searchDebounce.Schedule(_timeProvider);
    }

    // Zero-result empty state (bug-storefront-zero-result-search-no-message): the
    // EmptyState affordance restores the default catalog. It clears every catalog
    // filter in one action — search term AND category chip, because with both
    // active, clearing only the search could still leave a zero-result category —
    // then reloads synchronously: the click is explicit intent, so the pending
    // debounced load is cancelled rather than awaited (it would only re-fetch the
    // same already-unfiltered catalog when the stale term's timer fires).
    public Task ClearSearch()
    {
        searchDebounce.CancelPendingLoad();
        SearchTerm = "";
        SelectedCategoryId = null;
        CurrentPage = 1;
        SyncPageToUrl();
        return LoadProducts();
    }

    // ---- Pagination + URL sync ----

    // URL sync (pagination tasks 3.1/3.2): `page` is the only query param the
    // component owns (search/category are component state per design D3).
    // HandleLocationChanged skips when the parsed page equals the current one —
    // that covers our own replace-navigation from SyncPageToUrl, so back/forward
    // are the only events that trigger a reload from here.
    private void HandleLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var page = ReadPageFromUri();
        if (page == CurrentPage)
        {
            return;
        }

        CurrentPage = page;
        _ = _invokeAsync(LoadProducts);
    }

    private int ReadPageFromUri()
    {
        var query = new Uri(_navigationManager.Uri).Query;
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
        var uri = new Uri(_navigationManager.Uri);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (CurrentPage <= 1)
        {
            query.Remove("page");
        }
        else
        {
            query["page"] = CurrentPage.ToString();
        }

        var newQuery = query.ToString();
        var target = uri.GetLeftPart(UriPartial.Path)
            + (string.IsNullOrEmpty(newQuery) ? string.Empty : "?" + newQuery)
            + uri.Fragment;
        // User-driven page changes push a history entry so the browser back button
        // restores the previous page; programmatic syncs (search/category reset,
        // out-of-range clamp) replace to avoid polluting history.
        _navigationManager.NavigateTo(target, forceLoad: false, replace: replace);
    }

    // Single entry point for pagination controls: one URL update (history push) +
    // one LoadProducts — the LocationChanged handler sees the same page and stays
    // out of the way, so the load never happens twice.
    public async Task ChangePage(int page)
    {
        // Upper clamp mirrors StoreSearch.ChangePageAsync: don't rely solely on the
        // disabled state of the Next button (totalPages may have changed since render).
        var clamped = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        if (clamped == CurrentPage)
        {
            return;
        }

        CurrentPage = clamped;
        SyncPageToUrl(replace: false);
        await LoadProducts();
    }

    public void Dispose()
    {
        _navigationManager.LocationChanged -= HandleLocationChanged;
        // Cancel any pending debounced search load before tearing down disposeCts —
        // the linked delay must observe cancellation, never a disposed source.
        searchDebounce.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
        productsCts?.Dispose();
    }
}
