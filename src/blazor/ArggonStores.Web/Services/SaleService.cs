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

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions SaleOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(2),
        RetryCount = 2,
    };

    public async Task<QueryResult<CreateSaleResponse>> CreateSaleAsync(CreateSaleRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("sales");
        _cache.InvalidateByPrefix("cash");
        try
        {
            var data = await _apiClient.PostAsync<CreateSaleResponse>("/api/sales", request, ct);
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
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        // The "O" format carries the local UTC offset (+00:00 on UTC hosts —
        // Azure Container Apps, CI runners). A raw '+' in a query string decodes
        // to a SPACE server-side, so model binding 400s and Sales History shows
        // its load-error state only on UTC machines (bug-sales-history-400-under-
        // utc-hosts-unescaped-in-date-query). Escape the whole serialized value.
        if (fromDate.HasValue) query += $"&fromDate={Uri.EscapeDataString(fromDate.Value.ToString("O"))}";
        if (toDate.HasValue) query += $"&toDate={Uri.EscapeDataString(toDate.Value.ToString("O"))}";
        var key = QueryKeys.Sales(new { page, pageSize, search, fromDate, toDate, storeId = CurrentStoreId });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<SaleResponse>>("/api/sales" + query, ct),
            SalesListOptions,
            ct);
    }

    public Task<QueryResult<SalesStatsResponse>> GetSalesStatsAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.SalesStats(CurrentStoreId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SalesStatsResponse>("/api/sales/stats", ct),
            StatsOptions,
            ct);
    }

    public Task<QueryResult<SaleResponse>> GetSaleAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.Sale(id, CurrentStoreId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SaleResponse>($"/api/sales/{id}", ct),
            SaleOptions,
            ct);
    }

    public Task<QueryResult<SaleResponse>> GetSaleByExternalIdAsync(string externalId, CancellationToken ct = default)
    {
        var key = $"sale:external:{externalId}";
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<SaleResponse>($"/api/sales/by-external-id/{externalId}", ct),
            SaleOptions,
            ct);
    }

    public async Task<QueryResult<CardPaymentResponse>> ProcessCardPaymentAsync(CardPaymentRequest request, CancellationToken ct = default)
    {
        try
        {
            var data = await _apiClient.PostAsync<CardPaymentResponse>("/api/sales/card-payment", request, ct);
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

    public async Task VoidSaleAsync(Guid id, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("sales");
        _cache.InvalidateByPrefix("cash");
        _cache.Remove(QueryKeys.Sale(id, CurrentStoreId));
        await _apiClient.PostAsync<object>($"/api/sales/{id}/void", new { }, ct);
        _stockVersionService.Invalidate(CurrentStoreId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }
}
