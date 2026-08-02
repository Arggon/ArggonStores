using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services;

public class StorefrontService : IStorefrontService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public StorefrontService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions ProductListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(2),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
        RetryCount = 2,
    };

    private static readonly QueryOptions CartOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(30),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(2),
        RetryCount = 2,
    };

    private static readonly QueryOptions OrderStatusOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(1),
        RetryCount = 3,
    };

    public Task<QueryResult<PaginatedResponse<StorefrontProductDto>>> GetStorefrontProductsAsync(
        string? subdomain = null, string? search = null, int page = 1, int pageSize = 24)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (subdomain != null) query += $"&subdomain={Uri.EscapeDataString(subdomain)}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        var key = QueryKeys.StorefrontProducts(new { subdomain, search, page, pageSize });
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>("/api/storefront/products" + query),
            ProductListOptions);
    }

    public Task<QueryResult<StorefrontProductDto>> GetStorefrontProductAsync(Guid id)
    {
        var key = QueryKeys.StorefrontProduct(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<StorefrontProductDto>($"/api/storefront/products/{id}"),
            new QueryOptions { StaleTime = TimeSpan.FromMinutes(5), RetryCount = 2 });
    }

    public Task<QueryResult<PublicCartDto>> GetCartAsync(Guid cartId)
    {
        var key = QueryKeys.Cart(cartId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<PublicCartDto>($"/api/storefront/carts/{cartId}"),
            CartOptions);
    }

    public Task<PublicCartDto> CreateOrUpdateCartAsync(CreateOrUpdateCartRequest request, string? subdomain = null)
    {
        _cache.InvalidateByPrefix("cart");
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        return _apiClient.PublicPostAsync<PublicCartDto>("/api/storefront/carts" + query, request);
    }

    public Task DeleteCartAsync(Guid cartId, string? subdomain = null)
    {
        _cache.Remove(QueryKeys.Cart(cartId));
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        return _apiClient.PublicDeleteAsync($"/api/storefront/carts/{cartId}" + query);
    }

    public Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, string? subdomain = null)
    {
        _cache.InvalidateByPrefix("storefront:orders");
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        return _apiClient.PublicPostAsync<EcommerceOrderDto>("/api/storefront/orders" + query, request);
    }

    public Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id)
    {
        var key = QueryKeys.StorefrontOrder(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<EcommerceOrderDto>($"/api/storefront/orders/{id}"),
            OrderStatusOptions);
    }

    public Task<QueryResult<EcommerceOrderDto?>> GetOrderStatusAsync(string token)
    {
        var key = $"storefront:order:status:{token}";
        var headers = new Dictionary<string, string> { ["X-Order-Token"] = token };
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetWithHeadersAsync<EcommerceOrderDto?>("/api/storefront/orders/status", headers),
            OrderStatusOptions);
    }

    public Task<object> CreatePaymentPreferenceAsync(Guid orderId, string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return Task.FromResult<object>(new { error = "Token is required" });
        }
        var headers = new Dictionary<string, string> { ["X-Order-Token"] = token };
        return _apiClient.PublicPostWithHeadersAsync<object>($"/api/storefront/orders/{orderId}/payment-preference",
            new { }, headers);
    }
}
