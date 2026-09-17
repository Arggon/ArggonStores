using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services;

public class StoreProductClientService : IStoreProductClientService
{
    private readonly IApiClient _apiClient;
    private readonly StoreCacheService _cache;

    public StoreProductClientService(IApiClient apiClient, StoreCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions StoreProductsOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(2),
        RetryCount = 2,
    };

    public async Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(Guid storeId, CancellationToken ct = default)
    {
        var key = await _cache.GetStockVersionedKeyAsync("store-products", storeId, ct);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<ProductDto>>($"/api/stores/{storeId}/products", ct),
            StoreProductsOptions,
            ct);
    }

    public async Task AddStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default)
    {
        await _apiClient.PostAsync<object>($"/api/stores/{storeId}/products",
            new { ProductIds = new List<Guid> { productId } },
            ct);
        await _cache.InvalidateStockAsync(storeId);
    }

    public async Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken ct = default)
    {
        var result = await _apiClient.PostAsync<List<ProductDto>>($"/api/stores/{storeId}/products",
            new { ProductIds = productIds },
            ct);
        await _cache.InvalidateStockAsync(storeId);
        return result;
    }

    public async Task RemoveStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default)
    {
        await _apiClient.DeleteAsync($"/api/stores/{storeId}/products/{productId}", ct);
        await _cache.InvalidateStockAsync(storeId);
    }
}
