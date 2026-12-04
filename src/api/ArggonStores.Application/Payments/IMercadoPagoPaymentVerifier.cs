using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Payments;

public interface IMercadoPagoPaymentVerifier
{
    Task<string?> VerifyAgainstStoreAsync(
        Guid storeId,
        MercadoPagoPaymentDetails payment,
        string expectedPaymentId,
        CancellationToken cancellationToken = default);

    string? VerifyAgainstOrder(Guid storeId, MercadoPagoPaymentDetails payment, EcommerceOrder order);

    bool TryMapPaymentStatus(string? mercadoPagoStatus, out PaymentStatus paymentStatus);

    PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, EcommerceOrder order);

    string? VerifyAgainstSale(Guid storeId, MercadoPagoPaymentDetails payment, Sale sale);

    PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, Sale sale);

    decimal RoundMoney(decimal value);
}
