
namespace ArggonStores.Web.Services.Abstractions;




public interface IOrderService
{





    Task<QueryResult<PaginatedResponse<EcommerceOrderDto>>> GetOrdersAsync(
        int page = 1, int pageSize = 20, string? status = null, string? fulfillmentMethod = null,
        CancellationToken ct = default);

    Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default);

    Task<QueryResult<PaginatedResponse<EcommerceOrderDto>>> GetNeedsAttentionOrdersAsync(
        int page = 1, int pageSize = 20, CancellationToken ct = default);

    Task<int> GetAttentionCountAsync(CancellationToken ct = default);

    Task<List<OrderAttentionHistoryDto>> GetAttentionHistoryAsync(Guid id, CancellationToken ct = default);

    Task<EcommerceOrderDto?> ResolveAttentionAsync(
        Guid id,
        string expectedReason,
        DateTimeOffset expectedRaisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores = null,
        CancellationToken ct = default);

    Task UpdateOrderStatusAsync(Guid id, string status, CancellationToken ct = default);
}
