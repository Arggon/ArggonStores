using System.Globalization;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using MercadoPago.Client;
using MercadoPago.Client.Payment;
using MercadoPago.Error;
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

        try
        {
            var payment = await _paymentClient.GetAsync(parsedPaymentId, requestOptions, cancellationToken);
            if (payment is null)
            {
                _logger.LogWarning("MercadoPago payment lookup returned no payment for {PaymentId}.", paymentId);
                return null;
            }

            return MapPayment(payment);
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex))
        {
            throw ToRateLimited(ex);
        }
        catch (MercadoPagoApiException ex) when (IsServerError(ex))
        {
            throw ToServerError(ex);
        }
    }

    public async Task<MercadoPagoPaymentSearchPage> SearchByExternalReferenceAsync(
        Guid storeId,
        Guid orderId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var credentials = await _resolver.ResolveAsync(storeId, cancellationToken);
        if (credentials is null)
        {
            _logger.LogWarning(
                "MercadoPago is not configured for store {StoreId}; skipping payment search for order {OrderId}.",
                storeId, orderId);
            return new MercadoPagoPaymentSearchPage { Offset = offset, Limit = limit };
        }

        var request = new SearchRequest
        {
            Offset = offset,
            Limit = limit,
            Filters = new Dictionary<string, object>
            {
                ["external_reference"] = orderId.ToString("D"),
                ["sort"] = "date_created",
                ["criteria"] = "desc",
            }
        };
        var requestOptions = new RequestOptions { AccessToken = credentials.AccessToken };

        try
        {
            var page = await _paymentClient.SearchAsync(request, requestOptions, cancellationToken);
            var results = page?.Results?
                .Select(MapPayment)
                .ToList()
                ?? [];

            return new MercadoPagoPaymentSearchPage
            {
                Results = results,
                Total = page?.Paging?.Total ?? results.Count,
                Offset = page?.Paging?.Offset ?? offset,
                Limit = page?.Paging?.Limit ?? limit,
            };
        }
        catch (MercadoPagoApiException ex) when (IsRateLimited(ex))
        {
            throw ToRateLimited(ex);
        }
        catch (MercadoPagoApiException ex) when (IsServerError(ex))
        {
            throw ToServerError(ex);
        }
    }

    private static MercadoPagoPaymentDetails MapPayment(global::MercadoPago.Resource.Payment.Payment payment) => new()
    {
        Id = payment.Id?.ToString(CultureInfo.InvariantCulture),
        Status = payment.Status ?? string.Empty,
        ExternalReference = payment.ExternalReference,
        TransactionAmount = payment.TransactionAmount,
        TransactionAmountRefunded = payment.TransactionAmountRefunded,
        CurrencyId = payment.CurrencyId,
        StatusDetail = payment.StatusDetail,
        DateLastUpdated = payment.DateLastUpdated,
        CollectorId = payment.CollectorId?.ToString(CultureInfo.InvariantCulture)
    };

    private static bool IsRateLimited(MercadoPagoApiException ex) =>
        StatusOf(ex) == 429;

    private static bool IsServerError(MercadoPagoApiException ex)
    {
        var status = StatusOf(ex);
        return status is >= 500 and <= 599;
    }

    private static int? StatusOf(MercadoPagoApiException ex) =>
        ex.StatusCode ?? ex.ApiResponse?.StatusCode;

    private static MercadoPagoRateLimitedException ToRateLimited(MercadoPagoApiException ex)
    {
        TimeSpan? retryAfter = null;
        if (ex.ApiResponse?.Headers is { } headers)
        {
            foreach (var key in new[] { "Retry-After", "retry-after" })
            {
                if (!headers.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
                {
                    retryAfter = TimeSpan.FromSeconds(seconds);
                    break;
                }

                if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when))
                {
                    var delta = when - DateTimeOffset.UtcNow;
                    retryAfter = delta > TimeSpan.Zero ? delta : TimeSpan.Zero;
                    break;
                }
            }
        }

        return new MercadoPagoRateLimitedException(
            "MercadoPago rate limited the request.",
            retryAfter,
            StatusOf(ex));
    }

    private static MercadoPagoServerException ToServerError(MercadoPagoApiException ex) =>
        new(
            "MercadoPago returned a server error.",
            StatusOf(ex),
            ex);
}
