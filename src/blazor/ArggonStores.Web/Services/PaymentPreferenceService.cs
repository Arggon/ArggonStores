using ArggonStores.Shared;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class PaymentPreferenceService : IPaymentPreferenceService
{
    private readonly IApiClient _apiClient;

    public PaymentPreferenceService(IApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public async Task<PaymentPreferenceResponse> CreatePaymentPreferenceAsync(decimal amount, string? externalReference = null)
    {
        var request = new PaymentPreferenceRequest
        {
            Amount = amount,
            ExternalReference = externalReference ?? Guid.NewGuid().ToString()
        };

        return await _apiClient.PostAsync<PaymentPreferenceResponse>(
            "/api/sales/payment-preference",
            request
        );
    }

    public async Task<MercadoPagoConfig> GetMercadoPagoConfigAsync()
    {
        return await _apiClient.GetAsync<MercadoPagoConfig>("/api/sales/mercadopago-config");
    }
}