using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Payments;

/// <summary>
/// Shared store/order verification and status mapping for webhook + reconcile (#748).
/// Both entry points must use this collaborator so checks cannot drift.
/// </summary>
public interface IMercadoPagoPaymentVerifier
{
    /// <summary>
    /// Store-level checks (payment id, collector/user, currency) using the store's credentials.
    /// Returns a rejection reason, or null when the payment passes.
    /// </summary>
    Task<string?> VerifyAgainstStoreAsync(
        Guid storeId,
        MercadoPagoPaymentDetails payment,
        string expectedPaymentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Order-level checks (order.StoreId, amount == total at 2 decimals).
    /// Returns a rejection reason, or null when the payment passes.
    /// </summary>
    string? VerifyAgainstOrder(Guid storeId, MercadoPagoPaymentDetails payment, EcommerceOrder order);

    bool TryMapPaymentStatus(string? mercadoPagoStatus, out PaymentStatus paymentStatus);

    PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, EcommerceOrder order);

    decimal RoundMoney(decimal value);
}
