namespace ArggonStores.Application.Payments;

public interface IMercadoPagoGateway
{
    string GetPublicKey();
    Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default);
    /// <summary>Fetch an existing preference by id. Returns null when MP has no such
    /// preference (404) so callers can create a fresh one.</summary>
    Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(Guid storeId, string preferenceId, CancellationToken cancellationToken = default);
    Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default);
}
