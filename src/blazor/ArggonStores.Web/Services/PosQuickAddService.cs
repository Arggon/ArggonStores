using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// POS quick-add shortcuts. Lazily fetches the top-selling list once per
/// session (with an in-flight guard so concurrent triggers share one request),
/// then adds the indexed product to the cart, branching on unit type.
/// Failures are logged and swallowed: no throw, no toast.
/// </summary>
public class PosQuickAddService : IPosQuickAddService
{
    private const int MaxQuickAddIndex = 9;
    private const string WeightUnitType = "Weight";

    private readonly IProductService _productService;
    private readonly ICartState _cartState;
    private readonly ILogger<PosQuickAddService> _logger;
    private List<ProductDto>? _topSellingProducts;
    private Task<List<ProductDto>?>? _topSellingFetch;

    public PosQuickAddService(IProductService productService, ICartState cartState, ILogger<PosQuickAddService> logger)
    {
        _productService = productService;
        _cartState = cartState;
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
        try
        {
            if (product.UnitType == WeightUnitType)
            {
                await _cartState.AddItem(product, 1m);
            }
            else
            {
                await _cartState.AddItem(product, null, 1);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to add top-selling product {ProductId} at quick-add index {Index}",
                product.Id, index);
        }
    }

    public Task SelectPreviousAsync() => _cartState.SelectPrevious();

    public Task SelectNextAsync() => _cartState.SelectNext();

    public Task RemoveSelectedAsync() => _cartState.RemoveSelected();

    private Task<List<ProductDto>?> EnsureTopSellingLoadedAsync()
    {
        if (_topSellingProducts != null)
        {
            return Task.FromResult<List<ProductDto>?>(_topSellingProducts);
        }

        _topSellingFetch ??= FetchTopSellingAsync();
        return _topSellingFetch;
    }

    private async Task<List<ProductDto>?> FetchTopSellingAsync()
    {
        try
        {
            var result = await _productService.GetTopSellingAsync();
            _topSellingProducts = result?.Data ?? new();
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
