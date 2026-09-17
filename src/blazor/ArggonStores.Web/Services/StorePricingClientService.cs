using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services;

public class StorePricingClientService : IStorePricingClientService
{
    private readonly IApiClient _apiClient;
    private readonly StoreCacheService _cache;

    public StorePricingClientService(IApiClient apiClient, StoreCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions PriceHistoryOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(30),
        RetryCount = 2,
    };

    public async Task UpdateStoreProductPriceAsync(Guid storeId, Guid productId, UpdateStoreProductPriceRequest request, CancellationToken ct = default)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/products/{productId}/price", request, ct);
        await _cache.InvalidateStockAsync(storeId);
    }

    public Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken ct = default)
    {
        var key = $"store:{storeId}:product:{productId}:price-history";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<PriceHistoryDto>>($"/api/stores/{storeId}/products/{productId}/price-history", ct),
            PriceHistoryOptions,
            ct);
    }
}
