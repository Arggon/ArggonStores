using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using MercadoPago.Client;
using MercadoPago.Client.Payment;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Infrastructure.Payments;

public class MercadoPagoPaymentReader : IMercadoPagoPaymentReader
{
    private readonly IStoreMercadoPagoResolver _resolver;
    private readonly PaymentClient _paymentClient;
    private readonly ILogger<MercadoPagoPaymentReader> _logger;

    public MercadoPagoPaymentReader(
        IStoreMercadoPagoResolver resolver,
        PaymentClient paymentClient,
        ILogger<MercadoPagoPaymentReader> logger)
    {
        _resolver = resolver;
        _paymentClient = paymentClient;
        _logger = logger;
    }

    public async Task<MercadoPagoPaymentDetails?> GetPaymentAsync(
        Guid storeId,
        string paymentId,
        CancellationToken cancellationToken = default)
    {
        if (!long.TryParse(paymentId, out var parsedPaymentId))
        {
            _logger.LogWarning("MercadoPago payment id {PaymentId} is not numeric; skipping lookup.", paymentId);
            return null;
        }

        var credentials = await _resolver.ResolveAsync(storeId, cancellationToken);
        if (credentials is null)
        {
            _logger.LogWarning(
                "MercadoPago is not configured for store {StoreId}; skipping payment lookup for {PaymentId}.",
                storeId, paymentId);
            return null;
        }

        var requestOptions = new RequestOptions { AccessToken = credentials.AccessToken };

        var payment = await _paymentClient.GetAsync(parsedPaymentId, requestOptions, cancellationToken);

        if (payment is null)
        {
            _logger.LogWarning("MercadoPago payment lookup returned no payment for {PaymentId}.", paymentId);
            return null;
        }

        return new MercadoPagoPaymentDetails
        {
            Id = payment.Id?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Status = payment.Status ?? string.Empty,
            ExternalReference = payment.ExternalReference,
            TransactionAmount = payment.TransactionAmount,
            TransactionAmountRefunded = payment.TransactionAmountRefunded,
            CurrencyId = payment.CurrencyId,
            StatusDetail = payment.StatusDetail,
            DateLastUpdated = payment.DateLastUpdated,
            CollectorId = payment.CollectorId?.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
    }
}
