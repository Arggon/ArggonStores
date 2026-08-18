
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for dashboard statistics retrieval with query caching.
/// </summary>
public interface IDashboardService
{
    /// <summary>Gets dashboard stats from the cache, or fetches from the API if not cached.</summary>
    Task<QueryResult<DashboardStatsResponse>> GetStatsAsync(CancellationToken ct = default);
    /// <summary>Forces a fresh fetch of dashboard stats, bypassing the cache.</summary>
    Task<QueryResult<DashboardStatsResponse>> RefreshStatsAsync(CancellationToken ct = default);
}
