using ArggonStores.Web.Models;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class ProductService : IProductService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IAuthState _authState;

    public ProductService(IApiClient apiClient, IQueryCacheService cache, IAuthState authState)
    {
        _apiClient = apiClient;
        _cache = cache;
        _authState = authState;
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

    public Task<QueryResult<PaginatedResponse<ProductDto>>> GetProductsAsync(
        int page = 1, int pageSize = 20, string? search = null, string? categoryId = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrEmpty(categoryId)) query += $"&categoryId={categoryId}";
        var key = QueryKeys.Products(new { page, pageSize, search, categoryId, storeId = CurrentStoreId });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<ProductDto>>("/api/products" + query),
            ProductListOptions);
    }

    public Task<QueryResult<ProductDto>> GetProductByBarcodeAsync(string barcode)
    {
        var key = QueryKeys.ProductByBarcode(barcode, CurrentStoreId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<ProductDto>($"/api/products/barcode/{Uri.EscapeDataString(barcode)}"),
            new QueryOptions { StaleTime = TimeSpan.FromSeconds(30), RetryCount = 3 });
    }

    public Task<QueryResult<ProductDto>> GetProductAsync(Guid id)
    {
        var key = QueryKeys.Product(id, CurrentStoreId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<ProductDto>($"/api/products/{id}"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 });
    }

    public Task<QueryResult<List<ProductDto>>> GetTopSellingAsync()
    {
        var key = QueryKeys.TopSelling(CurrentStoreId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>("/api/products/top-selling"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }

    public Task<QueryResult<List<ProductDto>>> GetCatalogAsync()
    {
        var key = QueryKeys.Catalog();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>("/api/products/catalog"),
            CatalogOptions);
    }

    public Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request)
    {
        _cache.InvalidateByPrefix("products");
        return _apiClient.PostAsync<ProductDetailDto>("/api/products", request);
    }

    public Task<ProductDetailDto> UpdateProductAsync(Guid id, UpdateProductRequest request)
    {
        _cache.InvalidateByPrefix("products");
        _cache.Remove(QueryKeys.Product(id));
        return _apiClient.PutAsync<ProductDetailDto>($"/api/products/{id}", request);
    }

    public Task DeleteProductAsync(Guid id)
    {
        _cache.InvalidateByPrefix("products");
        _cache.Remove(QueryKeys.Product(id));
        return _apiClient.DeleteAsync($"/api/products/{id}");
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
