using ArggonStores.Shared;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class CashShiftService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public CashShiftService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    public async Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync()
    {
        var key = "cash:current-shift";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CashShiftResponse>("/api/cash/current-shift"),
            new QueryOptions { StaleTime = TimeSpan.FromSeconds(10), RetryCount = 2 });
    }

    public async Task<CashShiftResponse> StartShiftAsync(StartShiftRequest request)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashShiftResponse>("/api/cash/start-shift", request);
    }

    public async Task<CashShiftResponse> EndShiftAsync(EndShiftRequest request)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashShiftResponse>("/api/cash/end-shift", request);
    }

    public async Task<CashTransactionResponse> PayInAsync(PayInRequest request)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashTransactionResponse>("/api/cash/pay-in", request);
    }

    public async Task<CashTransactionResponse> PayOutAsync(PayOutRequest request)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashTransactionResponse>("/api/cash/pay-out", request);
    }

    public async Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetShiftsAsync(
        int page = 1, int pageSize = 20, Guid? cashierId = null,
        DateTime? from = null, DateTime? to = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (cashierId.HasValue) query += $"&cashierId={cashierId.Value}";
        if (from.HasValue) query += $"&from={from.Value:O}";
        if (to.HasValue) query += $"&to={to.Value:O}";
        var key = $"cash:shifts:{page}:{pageSize}:{cashierId}:{from}:{to}";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<CashShiftSummary>>("/api/cash/shifts" + query),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(1), RetryCount = 2 });
    }

    public async Task<QueryResult<CashShiftReport>> GetShiftReportAsync(string shiftId)
    {
        var key = $"cash:shift-report:{shiftId}";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CashShiftReport>($"/api/cash/shifts/{shiftId}/report"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }
}
