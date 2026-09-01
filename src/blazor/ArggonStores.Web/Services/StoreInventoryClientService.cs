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

    public async Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId, CancellationToken ct = default)
    {
        var key = await _cache.GetStockVersionedKeyAsync("store-inventory", storeId, ct);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<InventoryDto>>($"/api/stores/{storeId}/inventory", ct),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(1), RetryCount = 2 },
            ct);
    }

    public async Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request, CancellationToken ct = default)
    {
        await _apiClient.PutAsync<object>($"/api/stores/{storeId}/inventory/{productId}", request, ct);
        await _cache.InvalidateStockAsync(storeId);
    }
}
