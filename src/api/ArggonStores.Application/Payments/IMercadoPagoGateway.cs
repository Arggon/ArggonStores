namespace ArggonStores.Application.Payments;

public interface IMercadoPagoGateway
{
    string GetPublicKey();
    Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default);
    Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default);
}
