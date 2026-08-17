using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services;

public class StoreService : IStoreService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IStockVersionService _stockVersionService;
    private readonly IBroadcastChannelService _broadcastChannel;

    public StoreService(IApiClient apiClient, IQueryCacheService cache, IStockVersionService stockVersionService, IBroadcastChannelService broadcastChannel)
    {
        _apiClient = apiClient;
        _cache = cache;
        _stockVersionService = stockVersionService;
        _broadcastChannel = broadcastChannel;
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

    public Task<QueryResult<StoreDto>> GetStoreAsync(Guid id)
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

    public Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request)
    {
        _cache.InvalidateByPrefix("stores");
        return _apiClient.PublicPostAsync<RegisterStoreResponseDto>("/api/stores/register", request);
    }

    public Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.PutAsync<StoreDto>($"/api/stores/{id}", request);
    }

    public Task DeleteStoreAsync(Guid id)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.DeleteAsync($"/api/stores/{id}");
    }

    public async Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(Guid storeId)
    {
        var version = await _stockVersionService.GetAsync(storeId);
        var key = QueryKeys.StoreProducts(storeId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>($"/api/stores/{storeId}/products"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 });
    }

    public async Task AddStoreProductAsync(Guid storeId, Guid productId)
    {
        await _apiClient.PostAsync<object>($"/api/stores/{storeId}/products",
            new { ProductIds = new List<Guid> { productId } });
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public async Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds)
    {
        var result = await _apiClient.PostAsync<List<ProductDto>>($"/api/stores/{storeId}/products",
            new { ProductIds = productIds });
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
        return result;
    }

    public async Task RemoveStoreProductAsync(Guid storeId, Guid productId)
    {
        await _apiClient.DeleteAsync($"/api/stores/{storeId}/products/{productId}");
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public async Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId)
    {
        var version = await _stockVersionService.GetAsync(storeId);
        var key = QueryKeys.StoreInventory(storeId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<InventoryDto>>($"/api/stores/{storeId}/inventory"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(1), RetryCount = 2 });
    }

    public async Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/inventory/{productId}", request);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public async Task UpdateStoreProductPriceAsync(Guid storeId, Guid productId, UpdateStoreProductPriceRequest request)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/products/{productId}/price", request);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(Guid storeId, Guid productId)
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

    public Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(Guid productId)
    {
        var key = $"product:{productId}:stores";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreProductResult>>($"/api/marketplace/products/{productId}/stores"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }
}
