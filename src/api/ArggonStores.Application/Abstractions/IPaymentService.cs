using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Abstractions;

public interface IPaymentService
{
    string GetPublicKey();
    Task<(string InitPoint, string PreferenceId)> CreatePaymentPreferenceAsync(Guid orderId, EcommerceOrder order, string? storefrontBaseUrl = null);
    Task<(string InitPoint, string PreferenceId)> CreatePosPaymentPreferenceAsync(decimal amount, string externalReference, Guid userId);
    Task<(bool Success, long? PaymentId, string? StatusDetail, string? ErrorMessage)> ProcessCardPaymentAsync(string token, string paymentMethodId, int installments, string? issuerId, string? payerEmail, decimal amount, string externalReference);
}
