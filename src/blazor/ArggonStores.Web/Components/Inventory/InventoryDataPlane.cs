using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.Inventory;




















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





    public string SearchTerm { get; set; } = "";
    public string? SelectedCategoryId { get; set; }

    public List<ProductDto> Products { get; private set; } = new();
    public List<CategoryListDto> Categories { get; private set; } = new();

    public int CurrentPage { get; private set; } = 1;
    public int TotalPages { get; private set; } = 1;
    public int TotalCount { get; private set; }






    public bool IsBusy { get; private set; }







    internal Task? SearchDebounceTaskForTests => searchDebounce.PendingLoad;





    private int productsRequestId;
    private CancellationTokenSource? productsCts;








    private readonly CancellationTokenSource disposeCts = new();
    private readonly SearchDebounceScheduler searchDebounce;



    public async Task LoadProducts()
    {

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

            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error merging store inventory for store {StoreId}", _authState.StoreId);
            }
        }
        catch (OperationCanceledException)
        {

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



    public async Task SearchAndReloadAsync(string term)
    {
        SearchTerm = term;
        CurrentPage = 1;
        await LoadProducts();
    }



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



        searchDebounce.Dispose();
        productsCts?.Cancel();
        productsCts?.Dispose();
        disposeCts.Cancel();
        disposeCts.Dispose();
    }
}
