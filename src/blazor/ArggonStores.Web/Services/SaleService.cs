using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services;

public class SaleService : ISaleService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IStockVersionService _stockVersionService;
    private readonly IAuthState _authState;
    private readonly IBroadcastChannelService _broadcastChannel;

    public SaleService(IApiClient apiClient, IQueryCacheService cache, IStockVersionService stockVersionService, IAuthState authState, IBroadcastChannelService broadcastChannel)
    {
        _apiClient = apiClient;
        _cache = cache;
        _stockVersionService = stockVersionService;
        _authState = authState;
        _broadcastChannel = broadcastChannel;
    }

    private Guid? CurrentStoreId => Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null;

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

    public async Task<QueryResult<CreateSaleResponse>> CreateSaleAsync(CreateSaleRequest request)
    {
        _cache.InvalidateByPrefix("sales");
        _cache.InvalidateByPrefix("cash");
        try
        {
            var data = await _apiClient.PostAsync<CreateSaleResponse>("/api/sales", request);
            _stockVersionService.Invalidate(CurrentStoreId);
            await _broadcastChannel.PostMessageAsync("stock-changed");
            return QueryResult<CreateSaleResponse>.FromCache(data, isStale: false);
        }
        catch (Exception ex)
        {
            return QueryResult<CreateSaleResponse>.FromError(ex.Message);
        }
    }

    public Task<QueryResult<PaginatedResponse<SaleResponse>>> GetSalesAsync(
        int page = 1, int pageSize = 20, string? search = null,
        DateTime? fromDate = null, DateTime? toDate = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (fromDate.HasValue) query += $"&fromDate={fromDate.Value:O}";
        if (toDate.HasValue) query += $"&toDate={toDate.Value:O}";
        var key = QueryKeys.Sales(new { page, pageSize, search, fromDate, toDate, storeId = CurrentStoreId });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<SaleResponse>>("/api/sales" + query),
            SalesListOptions);
    }

    public Task<QueryResult<SalesStatsResponse>> GetSalesStatsAsync()
    {
        var key = QueryKeys.SalesStats(CurrentStoreId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SalesStatsResponse>("/api/sales/stats"),
            StatsOptions);
    }

    public Task<QueryResult<SaleResponse>> GetSaleAsync(Guid id)
    {
        var key = QueryKeys.Sale(id, CurrentStoreId);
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

    public async Task<QueryResult<CardPaymentResponse>> ProcessCardPaymentAsync(CardPaymentRequest request)
    {
        try
        {
            var data = await _apiClient.PostAsync<CardPaymentResponse>("/api/sales/card-payment", request);
            _stockVersionService.Invalidate(CurrentStoreId);
            _cache.InvalidateByPrefix("sales");
            await _broadcastChannel.PostMessageAsync("stock-changed");
            return QueryResult<CardPaymentResponse>.FromCache(data, isStale: false);
        }
        catch (Exception ex)
        {
            return QueryResult<CardPaymentResponse>.FromError(ex.Message);
        }
    }

    public async Task VoidSaleAsync(Guid id)
    {
        _cache.InvalidateByPrefix("sales");
        _cache.InvalidateByPrefix("cash");
        _cache.Remove(QueryKeys.Sale(id, CurrentStoreId));
        await _apiClient.PostAsync<object>($"/api/sales/{id}/void", new { });
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }
}
