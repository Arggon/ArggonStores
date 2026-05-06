using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class DashboardService
{
    private readonly ApiClient _apiClient;

    public DashboardService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<DashboardStats> GetStatsAsync()
        => _apiClient.GetAsync<DashboardStats>("/api/dashboard/stats");
}
