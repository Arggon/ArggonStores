using ArggonStores.Web.Models;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class ProductService : IProductService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IStockVersionService _stockVersionService;
    private readonly IAuthState _authState;
    private readonly IBroadcastChannelService _broadcastChannel;

    public ProductService(IApiClient apiClient, IQueryCacheService cache, IStockVersionService stockVersionService, IAuthState authState, IBroadcastChannelService broadcastChannel)
    {
        _apiClient = apiClient;
        _cache = cache;
        _stockVersionService = stockVersionService;
        _authState = authState;
        _broadcastChannel = broadcastChannel;
    }

    private Guid? CurrentStoreId => Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null;

    private static readonly QueryOptions ProductListOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(30),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
        RetryCount = 3,
    };

    private static readonly QueryOptions CatalogOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
        RetryCount = 2,
    };

    public async Task<QueryResult<PaginatedResponse<ProductDto>>> GetProductsAsync(
        int page = 1, int pageSize = 20, string? search = null, string? categoryId = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrEmpty(categoryId)) query += $"&categoryId={categoryId}";
        var version = await _stockVersionService.GetAsync(CurrentStoreId);
        var key = QueryKeys.Products(new { page, pageSize, search, categoryId, storeId = CurrentStoreId }, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<ProductDto>>("/api/products" + query),
            ProductListOptions);
    }

    public async Task<QueryResult<ProductDto>> GetProductByBarcodeAsync(string barcode)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId);
        var key = QueryKeys.ProductByBarcode(barcode, CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<ProductDto>($"/api/products/barcode/{Uri.EscapeDataString(barcode)}"),
            new QueryOptions { StaleTime = TimeSpan.FromSeconds(30), RetryCount = 3 });
    }

    public async Task<QueryResult<ProductDto>> GetProductAsync(Guid id)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId);
        var key = QueryKeys.Product(id, CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<ProductDto>($"/api/products/{id}"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 });
    }

    public async Task<QueryResult<List<ProductDto>>> GetTopSellingAsync()
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId);
        var key = QueryKeys.TopSelling(CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>("/api/products/top-selling"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }

    public async Task<QueryResult<List<ProductDto>>> GetCatalogAsync()
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId);
        var key = QueryKeys.Catalog(version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>("/api/products/catalog"),
            CatalogOptions);
    }

    public async Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request)
    {
        var result = await _apiClient.PostAsync<ProductDetailDto>("/api/products", request);
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
        return result;
    }

    public async Task<ProductDetailDto> UpdateProductAsync(Guid id, UpdateProductRequest request)
    {
        var result = await _apiClient.PutAsync<ProductDetailDto>($"/api/products/{id}", request);
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
        return result;
    }

    public async Task DeleteProductAsync(Guid id)
    {
        await _apiClient.DeleteAsync($"/api/products/{id}");
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }
}

public class CategoryService : ICategoryService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public CategoryService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions CategoryListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30),
        RetryCount = 2,
    };

    public Task<QueryResult<List<CategoryListDto>>> GetCategoriesAsync()
    {
        var key = QueryKeys.Categories();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<CategoryListDto>>("/api/categories"),
            CategoryListOptions);
    }

    public Task<QueryResult<CategoryListDto>> GetCategoryAsync(Guid id)
    {
        var key = QueryKeys.Category(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CategoryListDto>($"/api/categories/{id}"),
            CategoryListOptions);
    }

    public Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request)
    {
        _cache.InvalidateByPrefix("categories");
        return _apiClient.PostAsync<CategoryListDto>("/api/categories", request);
    }

    public Task<CategoryListDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request)
    {
        _cache.InvalidateByPrefix("categories");
        _cache.Remove(QueryKeys.Category(id));
        return _apiClient.PutAsync<CategoryListDto>($"/api/categories/{id}", request);
    }

    public Task DeleteCategoryAsync(Guid id)
    {
        _cache.InvalidateByPrefix("categories");
        _cache.Remove(QueryKeys.Category(id));
        return _apiClient.DeleteAsync($"/api/categories/{id}");
    }
}
