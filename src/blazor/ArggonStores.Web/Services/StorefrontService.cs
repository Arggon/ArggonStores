using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class StorefrontService
{
    private readonly ApiClient _apiClient;

    public StorefrontService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<PaginatedResponse<StorefrontProduct>> GetStorefrontProductsAsync(string? subdomain = null, string? search = null, int page = 1, int pageSize = 24)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (subdomain != null) query += $"&subdomain={Uri.EscapeDataString(subdomain)}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        return _apiClient.PublicGetAsync<PaginatedResponse<StorefrontProduct>>("/api/storefront/products" + query);
    }

    public Task<StorefrontProduct> GetStorefrontProductAsync(string id)
        => _apiClient.PublicGetAsync<StorefrontProduct>($"/api/storefront/products/{id}");

    public Task<StorefrontCart> GetCartAsync(string cartId)
        => _apiClient.PublicGetAsync<StorefrontCart>($"/api/storefront/carts/{cartId}");

    public Task<StorefrontCart> CreateOrUpdateCartAsync(CreateOrUpdateCartRequest request, string? subdomain = null)
    {
        var query = "";
        if (!string.IsNullOrEmpty(subdomain)) query = $"?subdomain={Uri.EscapeDataString(subdomain)}";
        return _apiClient.PublicPostAsync<StorefrontCart>("/api/storefront/carts" + query, request);
    }

    public Task DeleteCartAsync(string cartId, string? subdomain = null)
    {
        var query = "";
        if (!string.IsNullOrEmpty(subdomain)) query = $"?subdomain={Uri.EscapeDataString(subdomain)}";
        return _apiClient.PublicDeleteAsync($"/api/storefront/carts/{cartId}" + query);
    }

    public Task<StorefrontOrder> CreateOrderAsync(CreateStoreOrderRequest request, string? subdomain = null)
    {
        var query = "";
        if (!string.IsNullOrEmpty(subdomain)) query = $"?subdomain={Uri.EscapeDataString(subdomain)}";
        return _apiClient.PublicPostAsync<StorefrontOrder>("/api/storefront/orders" + query, request);
    }

    public Task<StorefrontOrder> GetOrderAsync(string id)
        => _apiClient.GetAsync<StorefrontOrder>($"/api/storefront/orders/{id}");

    public Task<StorefrontOrder?> GetOrderStatusAsync(string token)
        => _apiClient.PublicGetAsync<StorefrontOrder?>($"/api/storefront/orders/status?token={Uri.EscapeDataString(token)}");

    public Task<object> CreatePaymentPreferenceAsync(string orderId, string? token = null, string? email = null)
    {
        var query = "";
        if (!string.IsNullOrEmpty(token)) query += $"?token={Uri.EscapeDataString(token)}";
        if (!string.IsNullOrEmpty(email)) query += (string.IsNullOrEmpty(query) ? "?" : "&") + $"email={Uri.EscapeDataString(email)}";
        return _apiClient.PublicPostAsync<object>($"/api/storefront/orders/{orderId}/payment-preference" + query, new { });
    }
}
