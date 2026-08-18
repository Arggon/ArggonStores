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
        int page = 1, int pageSize = 20, string? search = null, string? categoryId = null,
        CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrEmpty(categoryId)) query += $"&categoryId={categoryId}";
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.Products(new { page, pageSize, search, categoryId, storeId = CurrentStoreId }, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<ProductDto>>("/api/products" + query, ct),
            ProductListOptions,
            ct);
    }

    public async Task<QueryResult<ProductDto>> GetProductByBarcodeAsync(string barcode, CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.ProductByBarcode(barcode, CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<ProductDto>($"/api/products/barcode/{Uri.EscapeDataString(barcode)}", ct),
            new QueryOptions { StaleTime = TimeSpan.FromSeconds(30), RetryCount = 3 },
            ct);
    }

    public async Task<QueryResult<ProductDto>> GetProductAsync(Guid id, CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.Product(id, CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<ProductDto>($"/api/products/{id}", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 },
            ct);
    }

    public async Task<QueryResult<List<ProductDto>>> GetTopSellingAsync(CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.TopSelling(CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>("/api/products/top-selling", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 },
            ct);
    }

    public async Task<QueryResult<PaginatedResponse<ProductCatalogDto>>> GetCatalogAsync(int page = 1, int pageSize = 100, CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.Catalog(page, pageSize, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<ProductCatalogDto>>($"/api/products/catalog?page={page}&pageSize={pageSize}", ct),
            CatalogOptions,
            ct);
    }

    public async Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request, CancellationToken ct = default)
    {
        var result = await _apiClient.PostAsync<ProductDetailDto>("/api/products", request, ct);
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
        return result;
    }

    public async Task<ProductDetailDto> UpdateProductAsync(Guid id, UpdateProductRequest request, CancellationToken ct = default)
    {
        var result = await _apiClient.PutAsync<ProductDetailDto>($"/api/products/{id}", request, ct);
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
        return result;
    }

    public async Task DeleteProductAsync(Guid id, CancellationToken ct = default)
    {
        await _apiClient.DeleteAsync($"/api/products/{id}", ct);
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

    public Task<QueryResult<List<CategoryListDto>>> GetCategoriesAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.Categories();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<CategoryListDto>>("/api/categories", ct),
            CategoryListOptions,
            ct);
    }

    public Task<QueryResult<CategoryListDto>> GetCategoryAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.Category(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CategoryListDto>($"/api/categories/{id}", ct),
            CategoryListOptions,
            ct);
    }

    public Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("categories");
        return _apiClient.PostAsync<CategoryListDto>("/api/categories", request, ct);
    }

    public Task<CategoryListDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("categories");
        _cache.Remove(QueryKeys.Category(id));
        return _apiClient.PutAsync<CategoryListDto>($"/api/categories/{id}", request, ct);
    }

    public Task DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("categories");
        _cache.Remove(QueryKeys.Category(id));
        return _apiClient.DeleteAsync($"/api/categories/{id}", ct);
    }
}
