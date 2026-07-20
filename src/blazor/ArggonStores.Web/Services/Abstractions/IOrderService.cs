using ArggonStores.Web.Models;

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
        int page = 1, int pageSize = 20, string? status = null, string? fulfillmentMethod = null);
    /// <summary>Gets a single order by its ID.</summary>
    Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(string id);
    /// <summary>Updates the status of an order (e.g., "confirmed", "shipped", "cancelled").</summary>
    Task UpdateOrderStatusAsync(string id, string status);
}
