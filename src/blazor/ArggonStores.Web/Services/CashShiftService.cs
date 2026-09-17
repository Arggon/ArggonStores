using ArggonStores.Shared;
using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class CashShiftService : ICashShiftService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public CashShiftService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions CurrentShiftOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(10),
        RetryCount = 2,
    };

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions ShiftsListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(1),
        RetryCount = 2,
    };

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions ShiftReportOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        RetryCount = 2,
    };

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions PendingReconciliationOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(30),
        RetryCount = 2,
    };

    public async Task<QueryResult<CashShiftResponse>> GetCurrentShiftAsync(CancellationToken ct = default)
    {
        var key = "cash:current-shift";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CashShiftResponse>("/api/cash/current-shift", ct),
            CurrentShiftOptions,
            ct);
    }

    public async Task<CashShiftResponse> StartShiftAsync(StartShiftRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashShiftResponse>("/api/cash/start-shift", request, ct);
    }

    public async Task<CashShiftResponse> EndShiftAsync(EndShiftRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashShiftResponse>("/api/cash/end-shift", request, ct);
    }

    public async Task<CashTransactionResponse> PayInAsync(PayInRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashTransactionResponse>("/api/cash/pay-in", request, ct);
    }

    public async Task<CashTransactionResponse> PayOutAsync(PayOutRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashTransactionResponse>("/api/cash/pay-out", request, ct);
    }

    public async Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetShiftsAsync(
        int page = 1, int pageSize = 20, Guid? cashierId = null,
        DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (cashierId.HasValue) query += $"&cashierId={cashierId.Value}";
        if (from.HasValue) query += $"&from={from.Value:O}";
        if (to.HasValue) query += $"&to={to.Value:O}";
        var key = $"cash:shifts:{page}:{pageSize}:{cashierId}:{from}:{to}";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<CashShiftSummary>>("/api/cash/shifts" + query, ct),
            ShiftsListOptions,
            ct);
    }

    public async Task<QueryResult<CashShiftReport>> GetShiftReportAsync(string shiftId, CancellationToken ct = default)
    {
        var key = $"cash:shift-report:{shiftId}";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CashShiftReport>($"/api/cash/shifts/{shiftId}/report", ct),
            ShiftReportOptions,
            ct);
    }

    public async Task<QueryResult<PaginatedResponse<CashShiftSummary>>> GetPendingReconciliationAsync(
        int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var key = $"cash-pending-reconciliation:{page}:{pageSize}";
        return await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<CashShiftSummary>>(
                $"/api/cash/shifts/pending-reconciliation?page={page}&pageSize={pageSize}", ct),
            PendingReconciliationOptions,
            ct);
    }

    public async Task<CashShiftResponse> ApproveAsync(Guid shiftId, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashShiftResponse>($"/api/cash/shifts/{shiftId}/approve", new { }, ct);
    }

    public async Task<CashShiftResponse> AdjustAsync(Guid shiftId, AdjustShiftRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cash");
        return await _apiClient.PostAsync<CashShiftResponse>($"/api/cash/shifts/{shiftId}/adjust", request, ct);
    }
}
