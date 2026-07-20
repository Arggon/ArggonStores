using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for public storefront operations (customer-facing).
/// Provides product browsing, cart management, order placement, and payment setup
/// for the online storefront experience.
/// </summary>
public interface IStorefrontService
{
    /// <summary>Gets a paginated list of products for the storefront, optionally filtered by search.</summary>
    Task<QueryResult<PaginatedResponse<StorefrontProduct>>> GetStorefrontProductsAsync(
        string? subdomain = null, string? search = null, int page = 1, int pageSize = 24);
    /// <summary>Gets a single storefront product by its ID.</summary>
    Task<QueryResult<StorefrontProduct>> GetStorefrontProductAsync(Guid id);
    /// <summary>Gets the current state of a storefront cart.</summary>
    Task<QueryResult<StorefrontCart>> GetCartAsync(Guid cartId);
    /// <summary>Creates a new cart or updates an existing one. Uses <c>subdomain</c> to scope the store.</summary>
    Task<StorefrontCart> CreateOrUpdateCartAsync(CreateOrUpdateCartRequest request, string? subdomain = null);
    /// <summary>Deletes a storefront cart by its ID.</summary>
    Task DeleteCartAsync(Guid cartId, string? subdomain = null);
    /// <summary>Converts a cart into an order. Uses <c>subdomain</c> to scope the store.</summary>
    Task<StorefrontOrder> CreateOrderAsync(CreateStoreOrderRequest request, string? subdomain = null);
    /// <summary>Gets a storefront order by its ID.</summary>
    Task<QueryResult<StorefrontOrder>> GetOrderAsync(Guid id);
    /// <summary>Gets the status of an order using its access token (no auth required).</summary>
    Task<QueryResult<StorefrontOrder?>> GetOrderStatusAsync(string token);
    /// <summary>Creates a payment preference for a storefront order.</summary>
    /// <param name="token">Optional access token for unauthenticated order payment.</param>
    Task<object> CreatePaymentPreferenceAsync(Guid orderId, string? token);
}
