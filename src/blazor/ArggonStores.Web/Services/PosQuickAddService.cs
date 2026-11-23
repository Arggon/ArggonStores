using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;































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




    private string? _topSellingVersion;






    private Task<List<ProductDto>?>? _topSellingFetch;
    private string? _topSellingFetchVersion;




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
