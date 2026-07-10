using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Abstractions;

public interface IOrderService
{
    Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, Guid storeId);
    Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id, Guid? storeId = null);
    Task<EcommerceOrder?> GetOrderEntityByIdAsync(Guid id);
    Task<EcommerceOrderDto?> GetOrderByTokenAsync(string token);
    Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token);
    Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(string? status, int page, int pageSize, Guid? storeId = null, FulfillmentMethod? fulfillmentMethod = null);
    Task<EcommerceOrderDto> UpdateOrderStatusAsync(Guid id, string newStatusValue, string? processedByUserId, Guid? storeId = null);
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string paymentStatus);
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus);
}
