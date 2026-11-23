
namespace ArggonStores.Web.Services.Abstractions;




public interface IDashboardService
{

    Task<QueryResult<DashboardStatsResponse>> GetStatsAsync(CancellationToken ct = default);

    Task<QueryResult<DashboardStatsResponse>> RefreshStatsAsync(CancellationToken ct = default);
}
