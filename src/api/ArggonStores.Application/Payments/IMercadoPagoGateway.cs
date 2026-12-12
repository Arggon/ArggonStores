namespace ArggonStores.Application.Payments;

public interface IMercadoPagoGateway
{
    Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default);
    Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(Guid storeId, string preferenceId, CancellationToken cancellationToken = default);
    Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default);
}
