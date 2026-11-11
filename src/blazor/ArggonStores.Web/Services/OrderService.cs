using ArggonStores.Web.Models;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class OrderService : IOrderService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public OrderService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions OrderListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(2),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
        RetryCount = 3,
    };

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions OrderDetailOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(1),
        RetryCount = 2,
    };

    public Task<QueryResult<PaginatedResponse<EcommerceOrderDto>>> GetOrdersAsync(
        int page = 1, int pageSize = 20, string? status = null, string? fulfillmentMethod = null,
        CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(status)) query += $"&status={status}";
        if (!string.IsNullOrEmpty(fulfillmentMethod)) query += $"&fulfillmentMethod={fulfillmentMethod}";
        var key = QueryKeys.Orders(new { page, pageSize, status, fulfillmentMethod });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<EcommerceOrderDto>>("/api/storefront/orders" + query, ct),
            OrderListOptions,
            ct);
    }

    public Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.Order(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<EcommerceOrderDto>($"/api/storefront/orders/{id}", ct),
            OrderDetailOptions,
            ct);
    }

    public Task<QueryResult<PaginatedResponse<EcommerceOrderDto>>> GetNeedsAttentionOrdersAsync(
        int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var key = QueryKeys.Orders(new { page, pageSize, needsAttention = true });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<PaginatedResponse<EcommerceOrderDto>>($"/api/storefront/orders?page={page}&pageSize={pageSize}&needsAttention=true", ct),
            OrderListOptions,
            ct);
    }

    public async Task<int> GetAttentionCountAsync(CancellationToken ct = default)
    {
        // Not cached: the badge must reflect a just-raised or just-resolved flag.
        var result = await _apiClient.GetAsync<OrderAttentionCountDto>("/api/storefront/orders/attention-count", ct);
        return result?.Count ?? 0;
    }

    public async Task<List<OrderAttentionHistoryDto>> GetAttentionHistoryAsync(Guid id, CancellationToken ct = default)
    {
        // Not cached: a resolve or a webhook raise must show up on the next open.
        return await _apiClient.GetAsync<List<OrderAttentionHistoryDto>>($"/api/storefront/orders/{id}/attention-history", ct) ?? [];
    }

    public async Task<EcommerceOrderDto?> ResolveAttentionAsync(
        Guid id,
        string expectedReason,
        DateTimeOffset expectedRaisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores = null,
        CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("orders");
        _cache.Remove(QueryKeys.Order(id));
        return await _apiClient.PostAsync<EcommerceOrderDto>($"/api/storefront/orders/{id}/attention/resolve",
            new ResolveAttentionRequest
            {
                ExpectedReason = expectedReason,
                ExpectedRaisedAt = expectedRaisedAt,
                StockRestores = stockRestores?.ToList()
            }, ct);
    }

    public Task UpdateOrderStatusAsync(Guid id, string status, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("orders");
        _cache.Remove(QueryKeys.Order(id));
        return _apiClient.PutAsync<object>($"/api/storefront/orders/{id}/status", new UpdateOrderStatusRequest { Status = status }, ct);
    }
}
