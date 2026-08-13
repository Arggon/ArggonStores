namespace ArggonStores.Application.Payments;

public interface IMercadoPagoGateway
{
    string GetPublicKey();
    Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(MercadoPagoPreferenceRequest request);
    Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(MercadoPagoCardPaymentRequest request);
}
