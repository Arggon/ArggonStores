using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class OrderService
{
    private readonly ApiClient _apiClient;

    public OrderService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(int page = 1, int pageSize = 20, string? status = null, string? fulfillmentMethod = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(status)) query += $"&status={status}";
        if (!string.IsNullOrEmpty(fulfillmentMethod)) query += $"&fulfillmentMethod={fulfillmentMethod}";
        return _apiClient.GetAsync<PaginatedResponse<EcommerceOrderDto>>("/api/storefront/orders" + query);
    }

    public Task<EcommerceOrderDto> GetOrderAsync(string id)
        => _apiClient.GetAsync<EcommerceOrderDto>($"/api/storefront/orders/{id}");

    public Task<EcommerceOrderDto> GetOrderStatusAsync(string token)
        => _apiClient.PublicGetAsync<EcommerceOrderDto>($"/api/storefront/orders/status?token={Uri.EscapeDataString(token)}");

    public Task UpdateOrderStatusAsync(string id, string status)
        => _apiClient.PutAsync<object>($"/api/storefront/orders/{id}/status", new UpdateOrderStatusRequest { Status = status });
}
