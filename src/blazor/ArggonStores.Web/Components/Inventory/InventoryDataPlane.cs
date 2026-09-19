using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Inventory;

/// <summary>
/// Data plane of the Inventory page (spec inventory-component-decomposition-056,
/// task task-split-storefront-catalog-data-plane): the product-grid load (products +
/// store-inventory merge), category load, search/debounce, pagination, and the
/// request-staleness guards, plus the in-place grid mutations the stock/price modals
/// apply. All state changes land here; the page reads the properties below to render
/// and forwards user intent. Extracted verbatim from <c>Inventory.razor.cs</c> — no
/// behavioral change; InventoryPageTest is the contract.
/// </summary>
/// <remarks>
/// Component-owned helper (the <see cref="SearchDebounceScheduler"/> pattern, same
/// choice as <c>StorefrontCatalogDataPlane</c>), NOT a DI-registered state container:
/// the page instance is the unit of per-visit state and Dispose must cascade with
/// it (the debounce/disposal semantics are pinned by tests that dispose the page and
/// assert no fetch follows). Collaborators arrive through the constructor; the page
/// forwards its render plumbing (<paramref name="stateChanged"/> — called at exactly
/// the points <c>StateHasChanged</c> was called before; <paramref name="invokeAsync"/>
/// — dispatcher scheduling for debounce-triggered loads).
/// </remarks>
public sealed class InventoryDataPlane : IDisposable
{
    private readonly IStoreInventoryClientService _storeService;
    private readonly IProductService _productService;
    private readonly ICategoryService _categoryService;
    private readonly IAuthState _authState;
    private readonly ILogger _logger;
    private readonly TimeProvider? _timeProvider;
    private readonly Action _stateChanged;
    private readonly Func<Func<Task>, Task> _invokeAsync;
    private readonly Action<string, bool> _showToast;

    public InventoryDataPlane(
        IStoreInventoryClientService storeService,
        IProductService productService,
        ICategoryService categoryService,
        IAuthState authState,
        ILogger logger,
        TimeProvider? timeProvider,
        Action stateChanged,
        Func<Func<Task>, Task> invokeAsync,
        Action<string, bool> showToast)
    {
        _storeService = storeService;
        _productService = productService;
        _categoryService = categoryService;
        _authState = authState;
        _logger = logger;
        _timeProvider = timeProvider;
        _stateChanged = stateChanged;
        _invokeAsync = invokeAsync;
        _showToast = showToast;
        searchDebounce = SearchDebounceScheduler.LinkedTo(disposeCts, () => _invokeAsync(LoadProducts));
    }

    // ---- View state: read by the Inventory markup after each load ----

    // Search debounce binds write these directly (same shape as the pre-extraction
    // fields the @bind expressions targeted).
    public string SearchTerm { get; set; } = "";
    public string? SelectedCategoryId { get; set; }

    public List<ProductDto> Products { get; private set; } = new();
    public List<CategoryListDto> Categories { get; private set; } = new();

    public int CurrentPage { get; private set; } = 1;
    public int TotalPages { get; private set; } = 1;
    public int TotalCount { get; private set; }

    // Load flag + response-staleness guard (task-issue-4): PagerNav's
    // disabled-by-busy state is only a visual/a11y affordance — the host owns
    // request gating under load. Each LoadProducts cancels the previous
    // in-flight load, and a superseded response is discarded instead of
    // clobbering the grid (same pattern as StorefrontCatalog's data plane).
    public bool IsBusy { get; private set; }

    // Test seam (task-port-deterministic-debounce-seam-to-inventorypagetest,
    // mirroring Storefront's SearchDebounceTaskForTests): awaiting the pending task
    // deterministically drives the asynchronous Task.Delay continuation and the
    // subsequent InvokeAsync(LoadProducts) to quiescence — no wall-clock polling,
    // which raced the thread pool under full-suite parallel load. Surfaced through
    // the Inventory page, the access point the tests already hold.
    internal Task? SearchDebounceTaskForTests => searchDebounce.PendingLoad;

    // Request cancellation + staleness (pagination tasks 2.1/2.2): each LoadProducts
    // gets its own CTS linked to the dispose CTS; a new load cancels the previous one.
    // Because WASM fetches are not abortable, the sequence guard below is what actually
    // keeps stale results out of the UI (design decisions 4 and 5).
    private int productsRequestId;
    private CancellationTokenSource? productsCts;

    // Search debounce (task-replace-remaining-systemtimerstimer-debounces): the
    // shared scheduler (same pattern as StorefrontCatalog, spec 056) cancels the
    // previous pending delay on every keystroke, so the load fires only after the
    // full 500 ms quiet period, driven through the injected TimeProvider so tests
    // advance it deterministically. Each pending delay is linked to disposeCts, so
    // disposal mid-debounce cancels it and no fetch can happen afterwards. Built
    // in the constructor because field initializers cannot reference this.disposeCts.
    private readonly CancellationTokenSource disposeCts = new();
    private readonly SearchDebounceScheduler searchDebounce;

    // ---- Loads ----

    public async Task LoadProducts()
    {
        // Cancel any in-flight load and start a fresh linked CTS for this request.
        productsCts?.Cancel();
        productsCts?.Dispose();
        productsCts = CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token);
        var requestId = ++productsRequestId;

        try
        {
            if (string.IsNullOrEmpty(_authState.StoreId))
            {
                return;
            }

            IsBusy = true;
            var response = await _productService.GetProductsAsync(CurrentPage, pageSize, SearchTerm, SelectedCategoryId, productsCts.Token);
            if (requestId != productsRequestId)
            {
                // A newer load superseded this one (rapid page/search/category
                // change); discard the stale response instead of clobbering the UI.
                return;
            }

            var data = response.Data;
            if (data != null)
            {
                Products = data.Items.ToList();
                TotalCount = data.TotalCount;
                TotalPages = data.TotalPages;
            }

            try
            {
                var inventoryResult = await _storeService.GetStoreInventoryAsync(Guid.Parse(_authState.StoreId!), productsCts.Token);
                if (requestId != productsRequestId)
                {
                    return;
                }

                if (inventoryResult.Data != null)
                {
                    var inventory = inventoryResult.Data;
                    for (var i = 0; i < Products.Count; i++)
                    {
                        var product = Products[i];
                        var inv = inventory.FirstOrDefault(inv => inv.ProductId == product.Id);
                        if (inv != null)
                        {
                            Products[i] = product with { Stock = inv.Stock, MinStock = inv.MinStock };
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded or disposed mid-merge: handled by the guard/finally.
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error merging store inventory for store {StoreId}", _authState.StoreId);
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled by a newer load or by disposal: not an error, leave the UI as-is.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error loading products");
            _showToast("Error al cargar productos", true);
        }
        finally
        {
            if (requestId == productsRequestId)
            {
                IsBusy = false;
                // Refresh the grid even when a guard above returned early; the
                // pager's busy affordance must clear with the request's outcome.
                // Disposal can race the in-flight load: re-rendering a disposed
                // component throws, so guard it (same as the storefront data plane).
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

    public async Task LoadCategories()
    {
        try
        {
            Categories = (await _categoryService.GetCategoriesAsync()).Data ?? new();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error loading product categories");
        }
    }

    // ---- Grid mutations ----

    // In-place row replacement for the stock/price modals: when the edited product is
    // on the current page the grid updates without a refetch; when it is not, the
    // caller keeps the modal's own copy current.
    public bool UpdateProduct(ProductDto updated)
    {
        var idx = Products.FindIndex(p => p.Id == updated.Id);
        if (idx < 0)
        {
            return false;
        }

        Products[idx] = updated;
        return true;
    }

    // ---- Search / filters / pagination ----

    public void HandleSearchInput()
    {
        CurrentPage = 1;
        searchDebounce.Schedule(_timeProvider);
    }

    public async Task OnCategoryChanged()
    {
        CurrentPage = 1;
        await LoadProducts();
    }

    // Barcode scan entry point and the restock deep-link locator share this shape:
    // replace the search term, restart at page 1, reload the grid.
    public async Task SearchAndReloadAsync(string term)
    {
        SearchTerm = term;
        CurrentPage = 1;
        await LoadProducts();
    }

    // PagerNav callback: the pager re-checks the page bounds itself; the busy
    // guard here owns request gating under load (see LoadProducts).
    public async Task ChangePage(int page)
    {
        if (IsBusy || page == CurrentPage)
        {
            return;
        }

        if (page >= 1 && page <= TotalPages)
        {
            CurrentPage = page;
            await LoadProducts();
        }
    }

    private const int pageSize = 20;

    public void Dispose()
    {
        // Cancel any pending debounced search load before tearing down disposeCts —
        // the linked delay must observe cancellation, never a disposed source.
        // Same hygiene for an in-flight product load linked to disposeCts.
        searchDebounce.Dispose();
        productsCts?.Cancel();
        productsCts?.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
    }
}
