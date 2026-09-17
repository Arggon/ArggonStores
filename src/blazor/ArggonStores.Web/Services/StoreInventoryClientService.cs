using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Inventory;

namespace ArggonStores.Web.Services;

public class StoreInventoryClientService : IStoreInventoryClientService
{
    private readonly IApiClient _apiClient;
    private readonly StoreCacheService _cache;

    public StoreInventoryClientService(IApiClient apiClient, StoreCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions InventoryOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(1),
        RetryCount = 2,
    };

    public async Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId, CancellationToken ct = default)
    {
        var key = await _cache.GetStockVersionedKeyAsync("store-inventory", storeId, ct);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<InventoryDto>>($"/api/stores/{storeId}/inventory", ct),
            InventoryOptions,
            ct);
    }

    public async Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request, CancellationToken ct = default)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/inventory/{productId}", request, ct);
        await _cache.InvalidateStockAsync(storeId);
    }
}
