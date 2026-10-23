using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Orders;

public interface IOrderService
{
    Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, Guid storeId, Guid? customerId = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetOrderEntityByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto?> GetOrderByTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(string? status, int page, int pageSize, Guid? storeId = null, FulfillmentMethod? fulfillmentMethod = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto> UpdateOrderStatusAsync(Guid id, string newStatusValue, string? processedByUserId, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string paymentStatus, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus, CancellationToken cancellationToken = default);

    /// <summary>
    /// Webhook entry point (#759): <paramref name="providerPaymentId"/> is the MercadoPago
    /// payment id (one PaymentTransaction row per id) and <paramref name="providerStatus"/>
    /// the raw MercadoPago status stored on that row.
    /// </summary>
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerPaymentId, string paymentStatus, string? providerStatus, CancellationToken cancellationToken = default);

    /// <summary>Cancels pending orders whose stock reservation outlived its TTL, releasing the stock. Returns how many were cancelled.</summary>
    Task<int> ExpireStaleReservationsAsync(TimeSpan cardTtl, TimeSpan cashTtl, int batchSize = 100, CancellationToken cancellationToken = default);
}
