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
    private readonly IWebhookEventRepository _webhookEventRepository;
    private readonly IMercadoPagoPaymentVerifier _paymentVerifier;
    private readonly ILogger<WebhookEventProcessor> _logger;

    public WebhookEventProcessor(
        IMercadoPagoPaymentReader paymentReader,
        IOrderService orderService,
        IWebhookEventRepository webhookEventRepository,
        IMercadoPagoPaymentVerifier paymentVerifier,
        ILogger<WebhookEventProcessor> logger)
    {
        _paymentReader = paymentReader;
        _orderService = orderService;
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
            // Paid after cancel/expiry (#746, #759): the order stays Cancelled with no sale
            // and no stock change. The payment is kept as its own PaymentTransaction row and
            // the ORDER carries the RefundRequired attention flag, so the event itself was
            // handled: it is Processed, not dead-lettered.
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
            // #759: the payment id is already recorded on another payment row (global
            // unique index). Terminal and logged; never a duplicate row.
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

        // #845: the requeue cap resets only on a new MP-side payment state.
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

        // Store-level checks first (id, receiving account, currency): they need only the
        // MP payment truth and this store's credentials, so a payment that is not this
        // store's never causes an order lookup at all.
        var storeFailure = await _paymentVerifier.VerifyAgainstStoreAsync(
            storeId, payment, webhookEvent.ProviderReference, cancellationToken);
        if (storeFailure is not null)
        {
            return await RejectAsync(webhookEvent, orderId, storeId, storeFailure, cancellationToken);
        }

        var order = await _orderService.GetOrderEntityByIdAsync(orderId, cancellationToken);

        if (order is null)
        {
            var reason = $"MercadoPago payment references unknown order {orderId}.";
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        // Security #723: the payment truth must belong to THIS store and THIS order.
        // Any mismatch is a permanent, logged rejection; the order is never touched.
        var verificationFailure = _paymentVerifier.VerifyAgainstOrder(storeId, payment, order);
        if (verificationFailure is not null)
        {
            return await RejectAsync(webhookEvent, orderId, storeId, verificationFailure, cancellationToken);
        }

        // #749: refunds, chargebacks, mediations and partial refunds of a paid order are
        // handled (not dead-lettered): OrderService decides under the order row lock.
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

        // An approval for an order that is already paid is no longer short-circuited here
        // (#759): OrderService decides under the order row lock. The same payment id is an
        // idempotent no-op (no second sale, stock deduction or row); a different payment id
        // is kept as its own row and flags the order DoubleCharge.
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



    // Money rounding shared with reconcile via IMercadoPagoPaymentVerifier (#748).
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

    // Classification is type-based only (spec-result-error-handling-092): never
    // inspect ex.Message, since rewording or localizing copy must not change behavior.
    private static bool IsTransient(Exception ex)
    {
        return ex is HttpRequestException
            or TimeoutException
            or System.Net.Sockets.SocketException
            or DbUpdateException
            or System.Data.Common.DbException
            or InsufficientStockException
            // Security P2-a (#746): a lost race on the order row is retryable (bounded by
            // the dispatcher's retry budget), never a permanent drop of a real approval.
            or OrderConcurrencyException
            // #748b: MP 429 from GetPaymentAsync must retry like other transient transport faults.
            or MercadoPagoRateLimitedException
            // #1086 / #973 S3a Reviewer: platform MP 5xx must retry like other upstream faults.
            or MercadoPagoServerException;
    }

    /// <summary>
    /// Security P3-3: a false result means the lease was lost (another worker reclaimed
    /// the event) and this worker's outcome was discarded; make that visible.
    /// </summary>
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
