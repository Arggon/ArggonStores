
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for public storefront operations (customer-facing).
/// Provides product browsing, cart management, order placement, and payment setup
/// for the online storefront experience.
/// </summary>
public interface IStorefrontService
{
    /// <summary>Gets a paginated list of products for the storefront, optionally filtered by search and category.</summary>
    Task<QueryResult<PaginatedResponse<StorefrontProductDto>>> GetStorefrontProductsAsync(
        string? subdomain = null, string? search = null, int page = 1, int pageSize = 24,
        Guid? categoryId = null, CancellationToken ct = default);
    /// <summary>Gets the categories that have active products for the storefront (public reference data).</summary>
    Task<QueryResult<List<StorefrontCategoryDto>>> GetStorefrontCategoriesAsync(string? subdomain = null, CancellationToken ct = default);
    /// <summary>Gets a single storefront product by its ID. Uses <c>subdomain</c> to scope the store.</summary>
    Task<QueryResult<StorefrontProductDto>> GetStorefrontProductAsync(Guid id, string? subdomain = null, CancellationToken ct = default);
    /// <summary>Gets the current state of a storefront cart. Uses <c>subdomain</c> to scope the store — the carts endpoint requires it.</summary>
    Task<QueryResult<PublicCartDto>> GetCartAsync(Guid cartId, string? subdomain = null, CancellationToken ct = default);
    /// <summary>Creates a new cart or updates an existing one. Uses <c>subdomain</c> to scope the store.</summary>
    Task<PublicCartDto> CreateOrUpdateCartAsync(CreateOrUpdateCartRequest request, string? subdomain = null, CancellationToken ct = default);
    /// <summary>
    /// Same upsert but carrying the customer's bearer token, so the API stamps the server
    /// cart with the customer id (openspec add-customer-checkout-profile, design D3).
    /// </summary>
    Task<PublicCartDto> CreateOrUpdateCartAsCustomerAsync(CreateOrUpdateCartRequest request, string accessToken, string? subdomain = null, CancellationToken ct = default);
    /// <summary>Deletes a storefront cart by its ID.</summary>
    Task DeleteCartAsync(Guid cartId, string? subdomain = null, CancellationToken ct = default);
    /// <summary>Converts a cart into an order (guest checkout, no bearer). Uses <c>subdomain</c> to scope the store.</summary>
    Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, string? subdomain = null, CancellationToken ct = default);
    /// <summary>
    /// Same order creation but carrying the customer's bearer token, so the API stamps the
    /// order with the customer id (openspec add-customer-checkout-profile, design D3). Without
    /// it the order is persisted as a guest order (CustomerId null) and never shows up in the
    /// account order history (bug-storefront-signed-in-orders-saved-as-guest).
    /// </summary>
    Task<EcommerceOrderDto> CreateOrderAsCustomerAsync(CreateOrderRequest request, string accessToken, string? subdomain = null, CancellationToken ct = default);
    /// <summary>Gets a storefront order by its ID.</summary>
    Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default);
    /// <summary>Gets the status of an order using its access token (no auth required).</summary>
    Task<QueryResult<EcommerceOrderDto?>> GetOrderStatusAsync(string token, CancellationToken ct = default);
    /// <summary>Creates a payment preference for a storefront order.</summary>
    /// <param name="token">Optional access token for unauthenticated order payment.</param>
    Task<PaymentPreferenceResponse> CreatePaymentPreferenceAsync(Guid orderId, string? token, CancellationToken ct = default);
}
