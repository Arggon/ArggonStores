using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class SaleService
{
    private readonly ApiClient _apiClient;

    public SaleService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<CreateSaleResponse> CreateSaleAsync(CreateSaleRequest request)
        => _apiClient.PostAsync<CreateSaleResponse>("/api/sales", request);

    public Task<PaginatedResponse<Sale>> GetSalesAsync(int page = 1, int pageSize = 20, string? search = null, DateTime? fromDate = null, DateTime? toDate = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (fromDate.HasValue) query += $"&fromDate={fromDate.Value:O}";
        if (toDate.HasValue) query += $"&toDate={toDate.Value:O}";
        return _apiClient.GetAsync<PaginatedResponse<Sale>>("/api/sales" + query);
    }

    public Task<SalesStats> GetSalesStatsAsync()
    {
        return _apiClient.GetAsync<SalesStats>("/api/sales/stats");
    }

    public Task<Sale> GetSaleAsync(string id)
        => _apiClient.GetAsync<Sale>($"/api/sales/{id}");

    public Task<Sale> GetSaleByExternalIdAsync(string externalId)
        => _apiClient.GetAsync<Sale>($"/api/sales/by-external-id/{externalId}");

    public Task VoidSaleAsync(string id)
        => _apiClient.PostAsync<object>($"/api/sales/{id}/void", new { });
}
