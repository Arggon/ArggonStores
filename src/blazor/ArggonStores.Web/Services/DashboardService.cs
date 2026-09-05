using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class DashboardService : IDashboardService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IStockVersionService _stockVersionService;
    private readonly IAuthState _authState;

    public DashboardService(IApiClient apiClient, IQueryCacheService cache, IStockVersionService stockVersionService, IAuthState authState)
    {
        _apiClient = apiClient;
        _cache = cache;
        _stockVersionService = stockVersionService;
        _authState = authState;
    }

    private Guid? CurrentStoreId => Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null;

    private static readonly QueryOptions DashboardOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(30),
        RefetchInterval = TimeSpan.FromMinutes(1),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
        RetryCount = 3,
    };

    public async Task<QueryResult<DashboardStatsResponse>> GetStatsAsync(CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.Dashboard(CurrentStoreId, version);
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<DashboardStatsResponse>("/api/dashboard/stats", ct),
            DashboardOptions,
            ct);
    }

    /// <summary>
    /// Force refresh dashboard stats (ignores cache).
    /// </summary>
    public async Task<QueryResult<DashboardStatsResponse>> RefreshStatsAsync(CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(CurrentStoreId, ct);
        var key = QueryKeys.Dashboard(CurrentStoreId, version);
        return await _cache.InvalidateAndFetchAsync(key,
            () => _apiClient.GetAsync<DashboardStatsResponse>("/api/dashboard/stats", ct),
            DashboardOptions,
            ct);
    }
}
