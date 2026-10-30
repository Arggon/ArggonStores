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

    /// <summary>Narrow platform lookup: order token → StoreId only (#1006 S2).</summary>
    Task<Guid?> ResolveStoreIdByOrderTokenAsync(string token, CancellationToken cancellationToken = default);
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

    /// <summary>
    /// #749: a refund, chargeback, mediation or partial refund reported by MercadoPago for
    /// <paramref name="providerPaymentId"/>, under the order's FOR UPDATE lock. A full refund
    /// or chargeback of the payment that paid a Paid order moves it to Refunded and restores
    /// its stock exactly once; mediation and partial refunds only raise the attention flag.
    /// A replay of the same provider status, an unknown payment id or an order that is not
    /// Paid/Refunded is a logged no-op. Returns the order (unchanged when ignored).
    /// </summary>
    Task<EcommerceOrderDto> ApplyPaymentReversalAsync(Guid orderId, string providerPaymentId, PaymentReversal reversal, string? providerStatus, decimal? refundedAmount, CancellationToken cancellationToken = default);

    /// <summary>Orders with an active attention flag, scoped to the store (#758).</summary>
    Task<PaginatedResponse<EcommerceOrderDto>> GetNeedsAttentionOrdersAsync(int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The order's attention history, newest first, capped at the latest
    /// OrderService.AttentionHistoryLimit (200) rows (#783). Null when the order is not in
    /// <paramref name="storeId"/>. ResolvedBy and the MercadoPago payment id are filled only
    /// when <paramref name="includeAdminFields"/> (store admins, i.e. Managers).
    /// </summary>
    Task<List<OrderAttentionHistoryDto>?> GetAttentionHistoryAsync(Guid orderId, Guid storeId, bool includeAdminFields, CancellationToken cancellationToken = default);

    /// <summary>How many orders have an active attention flag, scoped to the store (#758).</summary>
    Task<int> CountNeedsAttentionAsync(Guid? storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A Manager marks the order's attention flag as resolved (#758), under the order's
    /// FOR UPDATE lock. Throws <c>OrderNotFoundException</c> for an unknown or other-store
    /// order and <c>OrderConcurrencyException</c> (409) when no flag is active.
    /// </summary>
    /// <paramref name="expectedReason"/> and <paramref name="expectedRaisedAt"/> name the flag the
    /// Manager saw; a different active flag is a 409 (#790 P2-1).
    /// <paramref name="stockRestores"/> is optional (#749): when resolving PartialRefund, the
    /// Manager may name returned lines/quantities to restore; null or empty restores nothing.
    Task<EcommerceOrderDto> ResolveAttentionAsync(
        Guid orderId,
        Guid storeId,
        Guid resolvedBy,
        OrderAttentionReason expectedReason,
        DateTimeOffset expectedRaisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores = null,
        CancellationToken cancellationToken = default);

    /// <summary>Cancels pending orders whose stock reservation outlived its TTL, releasing the stock. Returns how many were cancelled.</summary>
    Task<int> ExpireStaleReservationsAsync(TimeSpan cardTtl, TimeSpan cashTtl, int batchSize = 100, CancellationToken cancellationToken = default);
}
