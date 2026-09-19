using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services;

public class MarketplaceClientService : IMarketplaceClientService
{
    private readonly IApiClient _apiClient;
    private readonly StoreCacheService _cache;

    public MarketplaceClientService(IApiClient apiClient, StoreCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions PublicOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(10),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1),
        RetryCount = 2,
    };

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions MarketplaceOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        RetryCount = 2,
    };

    // GET /api/public/stores projects List<StoreSummaryDto> (PublicController.GetAll);
    // deserialize summaries — PublicStoreDto is the shape of the by-subdomain endpoint only.
    public Task<QueryResult<List<StoreSummaryDto>>> GetPublicStoresAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.PublicStores();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<List<StoreSummaryDto>>("/api/public/stores", ct),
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
            MarketplaceOptions,
            ct);
    }

    public Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(Guid productId, CancellationToken ct = default)
    {
        var key = $"product:{productId}:stores";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreProductResult>>($"/api/marketplace/products/{productId}/stores", ct),
            MarketplaceOptions,
            ct);
    }
}
