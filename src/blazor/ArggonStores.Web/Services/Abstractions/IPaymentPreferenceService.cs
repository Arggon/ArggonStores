
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for payment preference creation and Mercado Pago configuration retrieval.
/// </summary>
public interface IPaymentPreferenceService
{
    /// <summary>Creates a Mercado Pago payment preference for the specified amount.</summary>
    /// <param name="amount">The payment amount.</param>
    /// <param name="externalReference">Optional external reference to associate with the payment.</param>
    Task<PaymentPreferenceResponse> CreatePaymentPreferenceAsync(decimal amount, string? externalReference = null, CancellationToken ct = default);
    /// <summary>Gets the Mercado Pago public configuration (e.g., public key) for client-side rendering.</summary>
    Task<MercadoPagoConfig> GetMercadoPagoConfigAsync(CancellationToken ct = default);
}
