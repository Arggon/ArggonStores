
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for e-commerce order management with query caching.
/// </summary>
public interface IOrderService
{
    /// <summary>Gets a paginated list of orders, optionally filtered by status and fulfillment method.</summary>
    /// <param name="page">The page number to retrieve (default 1).</param>
    /// <param name="pageSize">The number of orders per page (default 20).</param>
    /// <param name="status">Optional status filter (e.g., "pending", "shipped").</param>
    /// <param name="fulfillmentMethod">Optional fulfillment method filter (e.g., "delivery", "pickup").</param>
    Task<QueryResult<PaginatedResponse<EcommerceOrderDto>>> GetOrdersAsync(
        int page = 1, int pageSize = 20, string? status = null, string? fulfillmentMethod = null,
        CancellationToken ct = default);
    /// <summary>Gets a single order by its ID.</summary>
    Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default);
    /// <summary>Gets the orders with an active attention flag ("Necesita atención", #758).</summary>
    Task<QueryResult<PaginatedResponse<EcommerceOrderDto>>> GetNeedsAttentionOrdersAsync(
        int page = 1, int pageSize = 20, CancellationToken ct = default);
    /// <summary>Gets how many orders need attention, for the filter badge (#758).</summary>
    Task<int> GetAttentionCountAsync(CancellationToken ct = default);
    /// <summary>Gets the order's attention history, newest first, latest 200 rows (#783). ResolvedBy and the payment id only reach Managers.</summary>
    Task<List<OrderAttentionHistoryDto>> GetAttentionHistoryAsync(Guid id, CancellationToken ct = default);
    /// <summary>Marks the order's attention flag as resolved (Manager only, #758).</summary>
    Task<EcommerceOrderDto?> ResolveAttentionAsync(
        Guid id,
        string expectedReason,
        DateTimeOffset expectedRaisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores = null,
        CancellationToken ct = default);
    /// <summary>Updates the status of an order (e.g., "confirmed", "shipped", "cancelled").</summary>
    Task UpdateOrderStatusAsync(Guid id, string status, CancellationToken ct = default);
}
