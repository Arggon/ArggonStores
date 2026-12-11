using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Orders;

public interface IOrderService
{
    Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, Guid storeId, Guid? customerId = null, string? ipAddress = null, string? userAgent = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetOrderEntityByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto?> GetOrderByTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<Guid?> ResolveStoreIdByOrderTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(string? status, int page, int pageSize, Guid? storeId = null, FulfillmentMethod? fulfillmentMethod = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto> UpdateOrderStatusAsync(Guid id, string newStatusValue, string? processedByUserId, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string paymentStatus, CancellationToken cancellationToken = default);
    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus, CancellationToken cancellationToken = default);

    Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerPaymentId, string paymentStatus, string? providerStatus, CancellationToken cancellationToken = default);

    Task<EcommerceOrderDto> ApplyPaymentReversalAsync(Guid orderId, string providerPaymentId, PaymentReversal reversal, string? providerStatus, decimal? refundedAmount, CancellationToken cancellationToken = default);

    Task<PaginatedResponse<EcommerceOrderDto>> GetNeedsAttentionOrdersAsync(int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);

    Task<List<OrderAttentionHistoryDto>?> GetAttentionHistoryAsync(Guid orderId, Guid storeId, bool includeAdminFields, CancellationToken cancellationToken = default);

    Task<int> CountNeedsAttentionAsync(Guid? storeId, CancellationToken cancellationToken = default);

    Task<EcommerceOrderDto> ResolveAttentionAsync(
        Guid orderId,
        Guid storeId,
        Guid resolvedBy,
        OrderAttentionReason expectedReason,
        DateTimeOffset expectedRaisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores = null,
        CancellationToken cancellationToken = default);

    Task<int> ExpireStaleReservationsAsync(TimeSpan cardTtl, TimeSpan cashTtl, int batchSize = 100, CancellationToken cancellationToken = default);
}
