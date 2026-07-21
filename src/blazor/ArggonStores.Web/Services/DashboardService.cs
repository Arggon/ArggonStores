using ArggonStores.Shared;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class DashboardService : IDashboardService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public DashboardService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions DashboardOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(30),
        RefetchInterval = TimeSpan.FromMinutes(1),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
        RetryCount = 3,
    };

    public Task<QueryResult<DashboardStatsResponse>> GetStatsAsync()
    {
        var key = QueryKeys.Dashboard();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<DashboardStatsResponse>("/api/dashboard/stats"),
            DashboardOptions);
    }

    /// <summary>
    /// Force refresh dashboard stats (ignores cache).
    /// </summary>
    public Task<QueryResult<DashboardStatsResponse>> RefreshStatsAsync()
    {
        var key = QueryKeys.Dashboard();
        return _cache.InvalidateAndFetchAsync(key,
            () => _apiClient.GetAsync<DashboardStatsResponse>("/api/dashboard/stats"),
            DashboardOptions);
    }
}