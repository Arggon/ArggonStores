
namespace ArggonStores.Web.Services.Abstractions;




public interface IPaymentPreferenceService
{



    Task<PaymentPreferenceResponse> CreatePaymentPreferenceAsync(decimal amount, string? externalReference = null, CancellationToken ct = default);

    Task<MercadoPagoConfig> GetMercadoPagoConfigAsync(CancellationToken ct = default);
}
