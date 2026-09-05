
namespace ArggonStores.Application.Dashboard;

public interface IDashboardService
{
    Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default);
}
