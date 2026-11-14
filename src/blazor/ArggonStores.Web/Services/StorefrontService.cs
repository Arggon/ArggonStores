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

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions CatalogOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        RetryCount = 2,
    };

    public Task<QueryResult<PaginatedResponse<StorefrontProductDto>>> GetStorefrontProductsAsync(
        string? subdomain = null, string? search = null, int page = 1, int pageSize = 24,
        Guid? categoryId = null, CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (subdomain != null) query += $"&subdomain={Uri.EscapeDataString(subdomain)}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (categoryId.HasValue) query += $"&categoryId={categoryId.Value}";
        var key = QueryKeys.StorefrontProducts(subdomain, search, page, categoryId);
        return _cache.GetOrFetchAsync(key,
            async () => _apiClient.WithResolvedImages(await _apiClient.PublicGetAsync<PaginatedResponse<StorefrontProductDto>>("/api/storefront/products" + query, ct)),
            ProductListOptions,
            ct);
    }

    public Task<QueryResult<List<StorefrontCategoryDto>>> GetStorefrontCategoriesAsync(string? subdomain = null, CancellationToken ct = default)
    {
        var query = subdomain != null ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        var key = QueryKeys.StorefrontCategories(subdomain);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<List<StorefrontCategoryDto>>("/api/storefront/categories" + query, ct),
            CatalogOptions,
            ct);
    }

    public Task<QueryResult<StorefrontProductDto>> GetStorefrontProductAsync(Guid id, string? subdomain = null, CancellationToken ct = default)
    {
        // The API resolves the product in a store context (ResolveRequiredStoreAsync), so
        // the subdomain must travel with the request like every other storefront call —
        // otherwise the unknown-store semantics return 404 (issue #27).
        var query = subdomain != null ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        var key = QueryKeys.StorefrontProduct(id, subdomain);
        return _cache.GetOrFetchAsync(key,
            async () => _apiClient.WithResolvedImages(await _apiClient.PublicGetAsync<StorefrontProductDto>($"/api/storefront/products/{id}{query}", ct)),
            CatalogOptions,
            ct);
    }

    public Task<QueryResult<PublicCartDto>> GetCartAsync(Guid cartId, string? subdomain = null, CancellationToken ct = default)
    {
        // The carts endpoint resolves the cart in a store context (GetCartById declares
        // [FromQuery] string subdomain and ResolveRequiredStoreAsync 400s without one),
        // so the subdomain must travel with the request like every other storefront call
        // (task-storefront-getcartasync-sin-subdominio).
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        var key = QueryKeys.Cart(cartId, subdomain);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetAsync<PublicCartDto>($"/api/storefront/carts/{cartId}{query}", ct),
            CartOptions,
            ct);
    }

    public Task<PublicCartDto> CreateOrUpdateCartAsync(CreateOrUpdateCartRequest request, string? subdomain = null, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cart");
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        return _apiClient.PublicPostAsync<PublicCartDto>("/api/storefront/carts" + query, request, ct);
    }

    public Task<PublicCartDto> CreateOrUpdateCartAsCustomerAsync(CreateOrUpdateCartRequest request, string accessToken, string? subdomain = null, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("cart");
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        var headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {accessToken}" };
        return _apiClient.PublicPostWithHeadersAsync<PublicCartDto>("/api/storefront/carts" + query, request, headers, ct);
    }

    public Task DeleteCartAsync(Guid cartId, string? subdomain = null, CancellationToken ct = default)
    {
        _cache.Remove(QueryKeys.Cart(cartId, subdomain));
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        return _apiClient.PublicDeleteAsync($"/api/storefront/carts/{cartId}" + query, ct);
    }

    public Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, string? subdomain = null, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("storefront:orders");
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        return _apiClient.PublicPostAsync<EcommerceOrderDto>("/api/storefront/orders" + query, request, ct);
    }

    public Task<EcommerceOrderDto> CreateOrderAsCustomerAsync(CreateOrderRequest request, string accessToken, string? subdomain = null, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("storefront:orders");
        var query = !string.IsNullOrEmpty(subdomain) ? $"?subdomain={Uri.EscapeDataString(subdomain)}" : "";
        var headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {accessToken}" };
        return _apiClient.PublicPostWithHeadersAsync<EcommerceOrderDto>("/api/storefront/orders" + query, request, headers, ct);
    }

    public Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.StorefrontOrder(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<EcommerceOrderDto>($"/api/storefront/orders/{id}", ct),
            OrderStatusOptions,
            ct);
    }

    public Task<QueryResult<EcommerceOrderDto?>> GetOrderStatusAsync(string token, CancellationToken ct = default)
    {
        var key = $"storefront:order:status:{token}";
        var headers = new Dictionary<string, string> { ["X-Order-Token"] = token };
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.PublicGetWithHeadersAsync<EcommerceOrderDto?>("/api/storefront/orders/status", headers, ct),
            OrderStatusOptions,
            ct);
    }

    public Task<PaymentPreferenceResponse> CreatePaymentPreferenceAsync(Guid orderId, string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token))
        {
            throw new InvalidOperationException("Token is required");
        }
        var headers = new Dictionary<string, string> { ["X-Order-Token"] = token };
        return _apiClient.PublicPostWithHeadersAsync<PaymentPreferenceResponse>($"/api/storefront/orders/{orderId}/payment-preference",
            new { }, headers, ct);
    }
}
