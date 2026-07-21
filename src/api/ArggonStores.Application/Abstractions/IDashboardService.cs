using ArggonStores.Shared;

namespace ArggonStores.Application.Abstractions;

public interface IDashboardService
{
    Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null);
}
