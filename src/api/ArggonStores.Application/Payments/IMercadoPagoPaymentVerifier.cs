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

    decimal RoundMoney(decimal value);
}
