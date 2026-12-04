using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Orders;

public class WebhookEventProcessor : IWebhookEventProcessor
{
    private readonly IMercadoPagoPaymentReader _paymentReader;
    private readonly IOrderService _orderService;
    private readonly ISaleRepository _saleRepository;
    private readonly IWebhookEventRepository _webhookEventRepository;
    private readonly IMercadoPagoPaymentVerifier _paymentVerifier;
    private readonly ILogger<WebhookEventProcessor> _logger;

    public WebhookEventProcessor(
        IMercadoPagoPaymentReader paymentReader,
        IOrderService orderService,
        ISaleRepository saleRepository,
        IWebhookEventRepository webhookEventRepository,
        IMercadoPagoPaymentVerifier paymentVerifier,
        ILogger<WebhookEventProcessor> logger)
    {
        _paymentReader = paymentReader;
        _orderService = orderService;
        _saleRepository = saleRepository;
        _webhookEventRepository = webhookEventRepository;
        _paymentVerifier = paymentVerifier;
        _logger = logger;
    }

    public async Task<WebhookEventProcessingResult> ProcessAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
    {
        try
        {
            return await ProcessCoreAsync(webhookEvent, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (PaymentAfterCancellationException ex)
        {
            _logger.LogWarning(
                "MercadoPago payment {ProviderReference} was approved after order {OrderId} was cancelled or expired; the order stays cancelled and is flagged {AttentionReason}.",
                webhookEvent.ProviderReference,
                ex.OrderId,
                PaymentAfterCancellationException.RefundRequiredMarker);
            webhookEvent.MarkProcessed();
            await SaveOutcomeAsync(webhookEvent, cancellationToken);
            return WebhookEventProcessingResult.Processed;
        }
        catch (DuplicateProviderPaymentException ex)
        {
            var error = $"Rejected: {ex.Message}";
            _logger.LogWarning(
                "Rejected MercadoPago payment {ProviderReference}: it is already recorded on another payment transaction.",
                webhookEvent.ProviderReference);
            webhookEvent.MarkFailed(error);
            await SaveOutcomeAsync(webhookEvent, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(error);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            _logger.LogWarning(
                ex,
                "Transient failure processing MercadoPago webhook event for {ProviderReference}; it will be retried.",
                webhookEvent.ProviderReference);
            return WebhookEventProcessingResult.RetryableFailure(ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Permanent failure processing MercadoPago webhook event for {ProviderReference}.",
                webhookEvent.ProviderReference);

            var error = $"Permanent failure: {ex.Message}";
            webhookEvent.MarkFailed(error);
            await SaveOutcomeAsync(webhookEvent, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(error);
        }
    }

    private async Task<WebhookEventProcessingResult> ProcessCoreAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Fetching MercadoPago payment truth for {ProviderReference}.",
            webhookEvent.ProviderReference);

        if (webhookEvent.StoreId is not { } storeId)
        {
            var reason = "Webhook event has no associated store; cannot resolve MercadoPago credentials.";
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        var payment = await _paymentReader.GetPaymentAsync(storeId, webhookEvent.ProviderReference, cancellationToken);

        if (payment is null || !_paymentVerifier.TryMapPaymentStatus(payment.Status, out var mappedPaymentStatus))
        {
            var reason = payment is null
                ? "MercadoPago returned no payment data."
                : $"Unmapped payment status '{payment.Status}'.";
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        webhookEvent.RecordProviderState(ProviderStateFingerprint(payment));

        _logger.LogInformation(
            "Mapped MercadoPago status {ProviderStatus} to {DomainStatus} for {ProviderReference}.",
            payment.Status,
            mappedPaymentStatus,
            webhookEvent.ProviderReference);

        if (!Guid.TryParse(payment.ExternalReference, out var orderId))
        {
            var reason = string.IsNullOrWhiteSpace(payment.ExternalReference)
                ? "MercadoPago payment has no external reference to resolve an order."
                : $"MercadoPago external reference '{payment.ExternalReference}' is not a valid order id.";
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        var storeFailure = await _paymentVerifier.VerifyAgainstStoreAsync(
            storeId, payment, webhookEvent.ProviderReference, cancellationToken);
        if (storeFailure is not null)
        {
            return await RejectAsync(webhookEvent, orderId, storeId, storeFailure, cancellationToken);
        }

        var order = await _orderService.GetOrderEntityByIdAsync(orderId, cancellationToken);

        if (order is null)
        {
            return await ProcessPointOfSalePaymentAsync(webhookEvent, storeId, orderId, payment, cancellationToken);
        }

        var verificationFailure = _paymentVerifier.VerifyAgainstOrder(storeId, payment, order);
        if (verificationFailure is not null)
        {
            return await RejectAsync(webhookEvent, orderId, storeId, verificationFailure, cancellationToken);
        }

        if (_paymentVerifier.ClassifyReversal(payment, order) is { } reversal)
        {
            _logger.LogInformation(
                "Applying MercadoPago {Reversal} ({ProviderStatus}) to order {OrderId} for {ProviderReference}.",
                reversal,
                payment.Status,
                orderId,
                webhookEvent.ProviderReference);

            await _orderService.ApplyPaymentReversalAsync(orderId, webhookEvent.ProviderReference, reversal, payment.Status, payment.TransactionAmountRefunded, cancellationToken);

            webhookEvent.MarkProcessed();
            await SaveOutcomeAsync(webhookEvent, cancellationToken);
            return WebhookEventProcessingResult.Processed;
        }

        _logger.LogInformation(
            "Updating order {OrderId} to payment status {DomainStatus} for {ProviderReference}.",
            orderId,
            mappedPaymentStatus,
            webhookEvent.ProviderReference);

        await _orderService.UpdatePaymentStatusAsync(orderId, webhookEvent.ProviderReference, mappedPaymentStatus.ToString(), payment.Status, cancellationToken);

        webhookEvent.MarkProcessed();
        await SaveOutcomeAsync(webhookEvent, cancellationToken);

        _logger.LogInformation(
            "MercadoPago webhook event processed for {ProviderReference}.",
            webhookEvent.ProviderReference);

        return WebhookEventProcessingResult.Processed;
    }

    private async Task<WebhookEventProcessingResult> ProcessPointOfSalePaymentAsync(
        WebhookEvent webhookEvent,
        Guid storeId,
        Guid externalId,
        MercadoPagoPaymentDetails payment,
        CancellationToken cancellationToken)
    {
        var sale = await _saleRepository.GetByExternalIdAsync(externalId, cancellationToken);

        if (sale is null)
        {
            var reason = $"MercadoPago payment references unknown order {externalId}.";
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        if (_paymentVerifier.VerifyAgainstSale(storeId, payment, sale) is { } saleFailure)
        {
            _logger.LogWarning(
                "Rejected MercadoPago payment {ProviderReference} for the point-of-sale sale {SaleId} of store {StoreId}: {Reason}",
                webhookEvent.ProviderReference,
                sale.Id,
                storeId,
                saleFailure);
            var rejected = $"Rejected: {saleFailure}";
            await MarkFailedPermanentlyAsync(webhookEvent, rejected, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(rejected);
        }

        if (_paymentVerifier.ClassifyReversal(payment, sale) is { } reversal)
        {
            var reason = $"Review required: MercadoPago reported {reversal} for the card payment of the point-of-sale sale {sale.Id}; the webhook does not change the sale.";
            _logger.LogWarning(
                "AUDIT sale-payment-reversed: sale {SaleId} store {StoreId} raised {Reversal} for MercadoPago payment {ProviderPaymentId} at {At:o}; provider status {ProviderStatus} ({ProviderStatusDetail}), amount refunded {AmountRefunded}. The sale is left as it is until somebody reviews it.",
                sale.Id,
                storeId,
                reversal,
                webhookEvent.ProviderReference,
                DateTime.UtcNow,
                payment.Status,
                payment.StatusDetail,
                payment.TransactionAmountRefunded?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "0");
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        _logger.LogInformation(
            "MercadoPago payment {ProviderReference} belongs to the point-of-sale sale {SaleId} of store {StoreId} and is {ProviderStatus}; the point of sale completed it when it created the payment.",
            webhookEvent.ProviderReference,
            sale.Id,
            storeId,
            payment.Status);

        webhookEvent.MarkProcessed();
        await SaveOutcomeAsync(webhookEvent, cancellationToken);

        return WebhookEventProcessingResult.Processed;
    }

    private async Task<WebhookEventProcessingResult> RejectAsync(
        WebhookEvent webhookEvent,
        Guid orderId,
        Guid storeId,
        string reason,
        CancellationToken cancellationToken)
    {
        _logger.LogWarning(
            "Rejected MercadoPago payment {ProviderReference} for order {OrderId} of store {StoreId}: {Reason}",
            webhookEvent.ProviderReference,
            orderId,
            storeId,
            reason);
        await MarkFailedPermanentlyAsync(webhookEvent, $"Rejected: {reason}", cancellationToken);
        return WebhookEventProcessingResult.PermanentFailure($"Rejected: {reason}");
    }



    internal static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private async Task MarkFailedPermanentlyAsync(WebhookEvent webhookEvent, string reason, CancellationToken cancellationToken)
    {
        _logger.LogWarning(
            "Marking MercadoPago webhook event as failed permanently for {ProviderReference}: {Reason}",
            webhookEvent.ProviderReference,
            reason);

        webhookEvent.MarkFailed(reason);
        await SaveOutcomeAsync(webhookEvent, cancellationToken);
    }

    private static bool IsTransient(Exception ex)
    {
        return ex is HttpRequestException
            or TimeoutException
            or System.Net.Sockets.SocketException
            or DbUpdateException
            or System.Data.Common.DbException
            or InsufficientStockException
            or OrderConcurrencyException
            or MercadoPagoRateLimitedException
            or MercadoPagoServerException;
    }

    private static string ProviderStateFingerprint(MercadoPagoPaymentDetails payment)
    {
        var fingerprint = string.Join(
            '|',
            payment.Status,
            payment.StatusDetail,
            payment.TransactionAmountRefunded?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            payment.DateLastUpdated?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return fingerprint.Length <= 200 ? fingerprint : fingerprint[..200];
    }

    private async Task SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken)
    {
        if (!await _webhookEventRepository.SaveOutcomeAsync(webhookEvent, cancellationToken))
        {
            _logger.LogWarning(
                "Webhook event {WebhookEventId} ({Provider} {ProviderReference}): outcome {Status} not saved, the processing lease was lost to another worker.",
                webhookEvent.Id, webhookEvent.Provider, webhookEvent.ProviderReference, webhookEvent.Status);
        }
    }
}
