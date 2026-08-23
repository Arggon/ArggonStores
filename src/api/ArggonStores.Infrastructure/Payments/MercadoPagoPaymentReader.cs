using ArggonStores.Application.Payments;
using ArggonStores.Domain.Configuration;
using MercadoPago.Client.Payment;
using MercadoPago.Config;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Payments;

public class MercadoPagoPaymentReader : IMercadoPagoPaymentReader
{
    private readonly PosSettings _posSettings;
    private readonly PaymentClient _paymentClient;
    private readonly ILogger<MercadoPagoPaymentReader> _logger;

    public MercadoPagoPaymentReader(
        IOptions<PosSettings> posSettings,
        PaymentClient paymentClient,
        ILogger<MercadoPagoPaymentReader> logger)
    {
        _posSettings = posSettings.Value;
        _paymentClient = paymentClient;
        _logger = logger;
    }

    public async Task<MercadoPagoPaymentDetails?> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        if (!long.TryParse(paymentId, out var parsedPaymentId))
        {
            _logger.LogWarning("MercadoPago payment id {PaymentId} is not numeric; skipping lookup.", paymentId);
            return null;
        }

        MercadoPagoConfig.AccessToken = _posSettings.MercadoPago.AccessToken;

        var payment = await _paymentClient.GetAsync(parsedPaymentId);

        if (payment is null)
        {
            _logger.LogWarning("MercadoPago payment lookup returned no payment for {PaymentId}.", paymentId);
            return null;
        }

        return new MercadoPagoPaymentDetails
        {
            Status = payment.Status ?? string.Empty,
            ExternalReference = payment.ExternalReference
        };
    }
}
