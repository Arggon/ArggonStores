using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Payments;

public interface IPaymentService
{
    string GetPublicKey();
    Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(Guid orderId, EcommerceOrder order, string? storeSubdomain = null, CancellationToken cancellationToken = default);
    /// <summary>Account "Pagar ahora" (#892): same rules as the storefront preference, returning to the account order page.</summary>
    Task<(string InitPoint, string PreferenceId)> CreateAccountPaymentPreferenceAsync(Guid orderId, EcommerceOrder order, CancellationToken cancellationToken = default);
    /// <summary>#885: MercadoPago holds a live payment for the order (pending / in_process review); no retry until it settles.</summary>
    Task<bool> HasPaymentInReviewAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default);
    Task<(string InitPoint, string PreferenceId)> CreatePosPaymentPreferenceAsync(Guid storeId, decimal amount, string externalReference, Guid userId, CancellationToken cancellationToken = default);
    Task<(bool Success, long? PaymentId, string? StatusDetail, string? ErrorMessage)> ProcessCardPaymentAsync(Guid storeId, string token, string paymentMethodId, int installments, string? issuerId, string? payerEmail, decimal amount, string externalReference, CancellationToken cancellationToken = default);
}
