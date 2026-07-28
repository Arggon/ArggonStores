using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services;

public class SaleService : ISaleService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public SaleService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions SalesListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(1),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
        RetryCount = 3,
    };

    private static readonly QueryOptions StatsOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(30),
        RefetchInterval = TimeSpan.FromMinutes(1),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
        RetryCount = 3,
    };

    public Task<QueryResult<CreateSaleResponse>> CreateSaleAsync(CreateSaleRequest request)
    {
        _cache.InvalidateByPrefix("sales");
        return _cache.GetOrFetchAsync("sale:pending",
            () => _apiClient.PostAsync<CreateSaleResponse>("/api/sales", request),
            new QueryOptions { StaleTime = TimeSpan.Zero, RetryCount = 0 });
    }

    public Task<QueryResult<PaginatedResponse<SaleResponse>>> GetSalesAsync(
        int page = 1, int pageSize = 20, string? search = null,
        DateTime? fromDate = null, DateTime? toDate = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (fromDate.HasValue) query += $"&fromDate={fromDate.Value:O}";
        if (toDate.HasValue) query += $"&toDate={toDate.Value:O}";
        var key = QueryKeys.Sales(new { page, pageSize, search, fromDate, toDate });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<SaleResponse>>("/api/sales" + query),
            SalesListOptions);
    }

    public Task<QueryResult<SalesStatsResponse>> GetSalesStatsAsync()
    {
        var key = QueryKeys.SalesStats();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SalesStatsResponse>("/api/sales/stats"),
            StatsOptions);
    }

    public Task<QueryResult<SaleResponse>> GetSaleAsync(Guid id)
    {
        var key = QueryKeys.Sale(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SaleResponse>($"/api/sales/{id}"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 });
    }

    public Task<QueryResult<SaleResponse>> GetSaleByExternalIdAsync(string externalId)
    {
        var key = $"sale:external:{externalId}";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SaleResponse>($"/api/sales/by-external-id/{externalId}"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(2), RetryCount = 2 });
    }

    public Task<QueryResult<CardPaymentResponse>> ProcessCardPaymentAsync(CardPaymentRequest request)
    {
        return _cache.GetOrFetchAsync("sale:card-payment",
            () => _apiClient.PostAsync<CardPaymentResponse>("/api/sales/card-payment", request),
            new QueryOptions { StaleTime = TimeSpan.Zero, RetryCount = 0 });
    }

    public Task VoidSaleAsync(Guid id)
    {
        _cache.InvalidateByPrefix("sales");
        _cache.Remove(QueryKeys.Sale(id));
        return _apiClient.PostAsync<object>($"/api/sales/{id}/void", new { });
    }
}