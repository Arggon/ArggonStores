using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services;

public class StoreCrudService : IStoreCrudService
{
    private readonly IApiClient _apiClient;
    private readonly StoreCacheService _cache;

    public StoreCrudService(IApiClient apiClient, StoreCacheService cache)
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

    public Task<QueryResult<List<StoreSummaryDto>>> GetStoresAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.Stores();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<StoreSummaryDto>>("/api/stores", ct),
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
}
