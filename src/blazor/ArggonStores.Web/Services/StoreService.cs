using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class StoreService
{
    private readonly ApiClient _apiClient;
    private readonly QueryCacheService _cache;

    public StoreService(ApiClient apiClient, QueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions StoreListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30),
        RetryCount = 2,
    };

    private static readonly QueryOptions StoreDetailOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(2),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
        RetryCount = 2,
    };

    private static readonly QueryOptions PublicOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(10),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1),
        RetryCount = 2,
    };

    public Task<QueryResult<List<StoreDto>>> GetStoresAsync()
    {
        var key = QueryKeys.Stores();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreDto>>("/api/stores"),
            StoreListOptions);
    }

    public Task<QueryResult<StoreDto>> GetStoreAsync(string id)
    {
        var key = QueryKeys.Store(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StoreDto>($"/api/stores/{id}"),
            StoreDetailOptions);
    }

    public Task<QueryResult<StoreDto>> GetStoreBySubdomainAsync(string subdomain)
    {
        var key = QueryKeys.StoreBySubdomain(subdomain);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StoreDto>($"/api/stores/subdomain/{subdomain}"),
            StoreDetailOptions);
    }

    public Task<StoreDto> CreateStoreAsync(CreateStoreDto request)
    {
        _cache.InvalidateByPrefix("stores");
        return _apiClient.PostAsync<StoreDto>("/api/stores", request);
    }

    public Task<RegisterStoreResponseDto> RegisterStoreAsync(RegisterStoreRequest request)
    {
        _cache.InvalidateByPrefix("stores");
        return _apiClient.PublicPostAsync<RegisterStoreResponseDto>("/api/stores/register", request);
    }

    public Task<StoreDto> UpdateStoreAsync(string id, UpdateStoreDto request)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.PutAsync<StoreDto>($"/api/stores/{id}", request);
    }

    public Task DeleteStoreAsync(string id)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.DeleteAsync($"/api/stores/{id}");
    }

    public Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(string storeId)
    {
        var key = QueryKeys.StoreProducts(storeId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>($"/api/stores/{storeId}/products"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 });
    }

    public Task AddStoreProductAsync(string storeId, string productId)
    {
        _cache.Remove(QueryKeys.StoreProducts(storeId));
        return _apiClient.PostAsync<object>($"/api/stores/{storeId}/products",
            new { ProductIds = new List<string> { productId } });
    }

    public Task<List<ProductDto>> AddStoreProductsAsync(string storeId, List<string> productIds)
    {
        _cache.Remove(QueryKeys.StoreProducts(storeId));
        return _apiClient.PostAsync<List<ProductDto>>($"/api/stores/{storeId}/products",
            new { ProductIds = productIds });
    }

    public Task RemoveStoreProductAsync(string storeId, string productId)
    {
        _cache.Remove(QueryKeys.StoreProducts(storeId));
        return _apiClient.DeleteAsync($"/api/stores/{storeId}/products/{productId}");
    }

    public Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(string storeId)
    {
        var key = QueryKeys.StoreInventory(storeId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<InventoryDto>>($"/api/stores/{storeId}/inventory"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(1), RetryCount = 2 });
    }

    public Task UpdateInventoryAsync(string storeId, string productId, UpdateInventoryDto request)
    {
        _cache.Remove(QueryKeys.StoreInventory(storeId));
        return _apiClient.PutAsync<object>($"/api/stores/{storeId}/inventory/{productId}", request);
    }

    public Task UpdateStoreProductPriceAsync(string storeId, string productId, UpdateStoreProductPriceRequest request)
    {
        _cache.Remove(QueryKeys.StoreProducts(storeId));
        return _apiClient.PutAsync<object>($"/api/stores/{storeId}/products/{productId}/price", request);
    }

    public Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(string storeId, string productId)
    {
        var key = $"store:{storeId}:product:{productId}:price-history";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<PriceHistoryDto>>($"/api/stores/{storeId}/products/{productId}/price-history"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(30), RetryCount = 2 });
    }

    public Task<QueryResult<List<PublicStoreDto>>> GetPublicStoresAsync()
    {
        var key = QueryKeys.PublicStores();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<List<PublicStoreDto>>("/api/public/stores"),
            PublicOptions);
    }

    public Task<QueryResult<PublicStoreDto>> GetPublicStoreAsync(string subdomain)
    {
        var key = QueryKeys.PublicStore(subdomain);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<PublicStoreDto>($"/api/public/stores/{subdomain}"),
            PublicOptions);
    }

    public Task<QueryResult<List<SearchResult>>> SearchMarketplaceAsync(string query)
    {
        var key = QueryKeys.MarketplaceSearch(query);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<List<SearchResult>>($"/api/marketplace/search?query={Uri.EscapeDataString(query)}"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }

    public Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(string productId)
    {
        var key = $"product:{productId}:stores";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreProductResult>>($"/api/marketplace/products/{productId}/stores"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }
}