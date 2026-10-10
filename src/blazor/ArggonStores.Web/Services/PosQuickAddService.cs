using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// POS quick-add shortcuts. Lazily fetches the top-selling list once per
/// stock-version epoch (with an in-flight guard so concurrent triggers share one
/// request), then adds the indexed product to the cart, branching on unit type.
/// Failures are logged and swallowed: no throw, no toast.
/// <para>
/// Freshness (task-quickadd-cached-dto-stale): the cached list is tagged with the
/// store's stock version — the same seam that versions every other stock-bearing
/// product cache key — and the next activation refetches when the observed version
/// differs. Staleness directions covered by this mechanism:
/// <list type="bullet">
/// <item>Own sales (cash or card) and voids: <see cref="ISaleService"/> invalidates
/// the version in-tab on completion, so the very next activation refetches. Covers
/// both directions — depletion (stale-high would overstate stock) and the void's
/// restock.</item>
/// <item>Manager-side stock edits in the same tab (inventory update, product
/// create/edit/delete): the same version invalidation fires.</item>
/// <item>Any of the above in a sibling tab: the "stock-changed" BroadcastChannel
/// message invalidates the version here too.</item>
/// <item>Replenishments made outside this browser (another terminal, ERP): no
/// in-app event exists, but the version is served by the API and only memoized for
/// a few seconds, so the change is observed on a subsequent activation — eventual,
/// not immediate.</item>
/// <item>Not covered: the in-flight window (a fetch started before a version bump
/// serves its result once; the following activation refetches) and sessions with
/// no store context, where the version is pinned and the list stays once per
/// session, as before.</item>
/// </list>
/// </para>
/// </summary>
public class PosQuickAddService : IPosQuickAddService
{
    private const int MaxQuickAddIndex = 9;
    private const string WeightUnitType = "Weight";

    private readonly IProductService _productService;
    private readonly ICartState _cartState;
    private readonly IAuthState _authState;
    private readonly IStockVersionService _stockVersionService;
    private readonly ILogger<PosQuickAddService> _logger;
    private List<ProductDto>? _topSellingProducts;

    // The stock version the cached list was fetched under: a different version at
    // the next activation means some stock mutation happened in between (a sale,
    // a void, an inventory update) and the list must be refetched.
    private string? _topSellingVersion;

    // The in-flight fetch and the version it targets. A fetch that completes
    // synchronously runs its own finally (nulling the guard) before the
    // assignment below re-seats it, so the guard can hold a completed task —
    // which is why EnsureTopSellingLoadedAsync consults it only while it is
    // still genuinely in flight.
    private Task<List<ProductDto>?>? _topSellingFetch;
    private string? _topSellingFetchVersion;

    // Subscriber faults are isolated (spec state-container-error-isolation-105): a
    // throwing listener must not propagate into the shortcut dispatch, which the
    // layout relies on to never throw into the renderer.
    public event Action? OutOfStockRefused;

    public PosQuickAddService(
        IProductService productService,
        ICartState cartState,
        IAuthState authState,
        IStockVersionService stockVersionService,
        ILogger<PosQuickAddService> logger)
    {
        _productService = productService;
        _cartState = cartState;
        _authState = authState;
        _stockVersionService = stockVersionService;
        _logger = logger;
    }

    public async Task AddByIndexAsync(int index)
    {
        if (index < 1 || index > MaxQuickAddIndex) return;

        var products = await EnsureTopSellingLoadedAsync();
        if (products == null) return;

        var zeroBased = index - 1;
        if (zeroBased >= products.Count) return;

        var product = products[zeroBased];
        CartAddOutcome outcome;
        try
        {
            // The hotkey is the direct add that bypasses the search flow and the
            // entry modals, so it carries no local stock check of its own: the cart's
            // own gate refuses the out-of-stock add (bug-pos-quick-add-bypasses-
            // stock-gate) and the typed outcome is what turns that refusal into the
            // visible notice instead of a silent no-op.
            outcome = product.UnitType == WeightUnitType
                ? await _cartState.AddItem(product, 1m)
                : await _cartState.AddItem(product, null, 1);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to add top-selling product {ProductId} at quick-add index {Index}",
                product.Id, index);
            return;
        }

        if (outcome == CartAddOutcome.OutOfStock)
        {
            LoggerSafe(() => OutOfStockRefused?.Invoke());
        }
    }

    // A throwing listener must not escape into the keyboard-shortcut dispatch, whose
    // contract (spec pos-quick-add-078) is that no failure reaches the renderer.
    private void LoggerSafe(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "A quick-add out-of-stock listener threw");
        }
    }

    public Task SelectPreviousAsync() => _cartState.SelectPrevious();

    public Task SelectNextAsync() => _cartState.SelectNext();

    public Task RemoveSelectedAsync() => _cartState.RemoveSelected();

    private async Task<List<ProductDto>?> EnsureTopSellingLoadedAsync()
    {
        var version = await CurrentStockVersionSafeAsync();
        if (_topSellingProducts != null && _topSellingVersion == version)
        {
            return _topSellingProducts;
        }

        // In-flight sharing (spec pos-quick-add-078): concurrent triggers of the
        // same version share the one request. The IsCompleted filter matters: a
        // fetch that completed synchronously re-seats its finished task in the
        // guard (its own finally ran before the assignment), so without the filter
        // every later activation would replay that finished task — pinning the
        // cache across version changes and never retrying a failed fetch.
        if (_topSellingFetch is { IsCompleted: false } inFlight && _topSellingFetchVersion == version)
        {
            return await inFlight;
        }

        var fetch = FetchTopSellingAsync(version);
        _topSellingFetchVersion = version;
        _topSellingFetch = fetch;
        return await fetch;
    }

    private async Task<string> CurrentStockVersionSafeAsync()
    {
        try
        {
            return await _stockVersionService.GetAsync(CurrentStoreId);
        }
        catch (Exception ex)
        {
            // The real implementation maps every failure to a version string, so
            // this is belt-and-braces for the spec's never-throw invariant: when the
            // version cannot be read, keep serving the list under the version it was
            // fetched with (or force the fetch when none is cached) rather than
            // letting a freshness-check failure break the shortcut.
            _logger.LogWarning(ex, "Failed to read the stock version for POS quick add");
            return _topSellingVersion ?? "0";
        }
    }

    private Guid? CurrentStoreId => Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null;

    private async Task<List<ProductDto>?> FetchTopSellingAsync(string version)
    {
        try
        {
            var result = await _productService.GetTopSellingAsync();
            // The product service funnels through the query cache, which reports
            // failures as an IsError result with null data instead of throwing —
            // caching that null as an empty list would pin quick-add to "no
            // shortcuts" until the next stock change (found by the browser smoke:
            // one aborted fetch silenced every later activation). A failed fetch
            // must stay uncached so the next activation retries
            // (spec pos-quick-add-078).
            if (result is null || result.IsError)
            {
                _logger.LogWarning("Failed to load top-selling products for POS quick add: {Error}",
                    result?.Error ?? "no result");
                return null;
            }

            _topSellingProducts = result.Data ?? new();
            _topSellingVersion = version;
            return _topSellingProducts;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load top-selling products for POS quick add");
            return null;
        }
        finally
        {
            _topSellingFetch = null;
        }
    }
}
