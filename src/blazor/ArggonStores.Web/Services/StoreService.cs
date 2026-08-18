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

    public Task<QueryResult<List<StoreDto>>> GetStoresAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.Stores();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreDto>>("/api/stores", ct),
            StoreListOptions,
            ct);
    }

    public Task<QueryResult<StoreDto>> GetStoreAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.Store(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StoreDto>($"/api/stores/{id}", ct),
            StoreDetailOptions,
            ct);
    }

    public Task<QueryResult<StoreDto>> GetStoreBySubdomainAsync(string subdomain, CancellationToken ct = default)
    {
        var key = QueryKeys.StoreBySubdomain(subdomain);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StoreDto>($"/api/stores/subdomain/{subdomain}", ct),
            StoreDetailOptions,
            ct);
    }

    public Task<StoreDto> CreateStoreAsync(CreateStoreDto request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        return _apiClient.PostAsync<StoreDto>("/api/stores", request, ct);
    }

    public Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        return _apiClient.PublicPostAsync<RegisterStoreResponseDto>("/api/stores/register", request, ct);
    }

    public Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.PutAsync<StoreDto>($"/api/stores/{id}", request, ct);
    }

    public Task DeleteStoreAsync(Guid id, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.DeleteAsync($"/api/stores/{id}", ct);
    }

    public async Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(Guid storeId, CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(storeId, ct);
        var key = QueryKeys.StoreProducts(storeId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>($"/api/stores/{storeId}/products", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 },
            ct);
    }

    public async Task AddStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default)
    {
        await _apiClient.PostAsync<object>($"/api/stores/{storeId}/products",
            new { ProductIds = new List<Guid> { productId } },
            ct);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public async Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken ct = default)
    {
        var result = await _apiClient.PostAsync<List<ProductDto>>($"/api/stores/{storeId}/products",
            new { ProductIds = productIds },
            ct);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
        return result;
    }

    public async Task RemoveStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default)
    {
        await _apiClient.DeleteAsync($"/api/stores/{storeId}/products/{productId}", ct);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public async Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId, CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(storeId, ct);
        var key = QueryKeys.StoreInventory(storeId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<InventoryDto>>($"/api/stores/{storeId}/inventory", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(1), RetryCount = 2 },
            ct);
    }

    public async Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request, CancellationToken ct = default)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/inventory/{productId}", request, ct);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public async Task UpdateStoreProductPriceAsync(Guid storeId, Guid productId, UpdateStoreProductPriceRequest request, CancellationToken ct = default)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/products/{productId}/price", request, ct);
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }

    public Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken ct = default)
    {
        var key = $"store:{storeId}:product:{productId}:price-history";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<PriceHistoryDto>>($"/api/stores/{storeId}/products/{productId}/price-history", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(30), RetryCount = 2 },
            ct);
    }

    public Task<QueryResult<List<PublicStoreDto>>> GetPublicStoresAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.PublicStores();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<List<PublicStoreDto>>("/api/public/stores", ct),
            PublicOptions,
            ct);
    }

    public Task<QueryResult<PublicStoreDto>> GetPublicStoreAsync(string subdomain, CancellationToken ct = default)
    {
        var key = QueryKeys.PublicStore(subdomain);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<PublicStoreDto>($"/api/public/stores/{subdomain}", ct),
            PublicOptions,
            ct);
    }

    public Task<QueryResult<PaginatedResponse<SearchResult>>> SearchMarketplaceAsync(string query, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var key = QueryKeys.MarketplaceSearch(query, page, pageSize);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<PaginatedResponse<SearchResult>>($"/api/marketplace/search?query={Uri.EscapeDataString(query)}&page={page}&pageSize={pageSize}", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 },
            ct);
    }

    public Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(Guid productId, CancellationToken ct = default)
    {
        var key = $"product:{productId}:stores";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreProductResult>>($"/api/marketplace/products/{productId}/stores", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 },
            ct);
    }
}
