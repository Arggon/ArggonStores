using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Orders;

public class WebhookEventProcessor : IWebhookEventProcessor
{
    private readonly IMercadoPagoPaymentReader _paymentReader;
    private readonly IOrderService _orderService;
    private readonly IWebhookEventRepository _webhookEventRepository;
    private readonly IStoreMercadoPagoResolver _storeMercadoPagoResolver;
    private readonly string _expectedCurrency;
    private readonly ILogger<WebhookEventProcessor> _logger;

    public WebhookEventProcessor(
        IMercadoPagoPaymentReader paymentReader,
        IOrderService orderService,
        IWebhookEventRepository webhookEventRepository,
        IStoreMercadoPagoResolver storeMercadoPagoResolver,
        IOptions<PosSettings> posSettings,
        ILogger<WebhookEventProcessor> logger)
    {
        _paymentReader = paymentReader;
        _orderService = orderService;
        _webhookEventRepository = webhookEventRepository;
        _storeMercadoPagoResolver = storeMercadoPagoResolver;
        // Same resolution as MercadoPagoGateway.ResolveCurrencyCode: the currency every
        // preference and card payment is created in.
        var code = posSettings.Value.CurrencyCode;
        _expectedCurrency = string.IsNullOrWhiteSpace(code) ? PosSettings.DefaultCurrencyCode : code.Trim().ToUpperInvariant();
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

        if (payment is null || !TryMapPaymentStatus(payment.Status, out var mappedPaymentStatus))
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
        var storeFailure = await VerifyPaymentAgainstStoreAsync(webhookEvent, storeId, payment, cancellationToken);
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
        var verificationFailure = VerifyPaymentAgainstOrder(storeId, payment, order);
        if (verificationFailure is not null)
        {
            return await RejectAsync(webhookEvent, orderId, storeId, verificationFailure, cancellationToken);
        }

        // #749: refunds, chargebacks, mediations and partial refunds of a paid order are
        // handled (not dead-lettered): OrderService decides under the order row lock.
        if (ClassifyReversal(payment, order) is { } reversal)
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

    /// <summary>
    /// Checks that need only the MP payment (fetched with the store's token) and the
    /// store's credentials: the payment id, the receiving account and the currency.
    /// </summary>
    private async Task<string?> VerifyPaymentAgainstStoreAsync(
        WebhookEvent webhookEvent,
        Guid storeId,
        MercadoPagoPaymentDetails payment,
        CancellationToken cancellationToken)
    {
        // Security P3-1: the MP API must return the payment id, and it must be the
        // notified (signed) one.
        if (string.IsNullOrWhiteSpace(payment.Id))
        {
            return "MercadoPago returned a payment without an id.";
        }

        if (!string.Equals(payment.Id.Trim(), webhookEvent.ProviderReference.Trim(), StringComparison.Ordinal))
        {
            return $"payment id '{payment.Id}' does not match notified id '{webhookEvent.ProviderReference}'.";
        }

        var credentials = await _storeMercadoPagoResolver.ResolveAsync(storeId, cancellationToken);
        var expectedAccounts = new[] { credentials?.CollectorId, credentials?.UserId }
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!.Trim())
            .ToArray();
        if (expectedAccounts.Length == 0)
        {
            return "store has no MercadoPago collector/user id to verify the payment receiver.";
        }

        if (string.IsNullOrWhiteSpace(payment.CollectorId)
            || !expectedAccounts.Contains(payment.CollectorId.Trim(), StringComparer.Ordinal))
        {
            return $"payment collector '{payment.CollectorId}' is not the store's MercadoPago account.";
        }

        if (!string.Equals(payment.CurrencyId?.Trim(), _expectedCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return $"payment currency '{payment.CurrencyId}' is not '{_expectedCurrency}'.";
        }

        return null;
    }

    private static string? VerifyPaymentAgainstOrder(Guid storeId, MercadoPagoPaymentDetails payment, EcommerceOrder order)
    {
        if (order.StoreId != storeId)
        {
            return $"order belongs to another store ({order.StoreId}).";
        }

        // Security P3-2: compare at 2 decimals (MP amounts are cents) so a Total with
        // extra tax-computation decimals does not fail a legitimate payment forever.
        if (payment.TransactionAmount is not { } amount
            || RoundMoney(amount) != RoundMoney(order.Total))
        {
            return $"payment amount {payment.TransactionAmount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"} does not equal order total {order.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)}.";
        }

        return null;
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

    /// <summary>
    /// #749: which reversal (if any) a payment truth represents for this order.
    /// refunded / charged_back always go to the reversal path (a non-Paid order is ignored
    /// and logged there). in_mediation and a partially refunded approval only count once
    /// the order was paid; before that they keep the existing Pending/Paid mapping.
    /// </summary>
    internal static PaymentReversal? ClassifyReversal(MercadoPagoPaymentDetails payment, EcommerceOrder order)
    {
        var status = payment.Status?.Trim().ToLowerInvariant();
        var orderWasPaid = order.Status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled or EcommerceOrderStatus.Refunded;

        return status switch
        {
            "refunded" => PaymentReversal.Refunded,
            "charged_back" => PaymentReversal.ChargedBack,
            "in_mediation" when orderWasPaid => PaymentReversal.InMediation,
            "approved" when orderWasPaid && payment.TransactionAmountRefunded > 0m => PaymentReversal.PartialRefund,
            _ => null
        };
    }

    // Mirrors the mapping previously inlined in MercadoPagoWebhookController.TryMapPaymentStatus.
    private static bool TryMapPaymentStatus(string? mercadoPagoStatus, out PaymentStatus paymentStatus)
    {
        switch (mercadoPagoStatus?.Trim().ToLowerInvariant())
        {
            case "approved":
                paymentStatus = PaymentStatus.Paid;
                return true;
            case "rejected":
            case "cancelled":
                paymentStatus = PaymentStatus.Failed;
                return true;
            case "refunded":
            case "charged_back":
                // #749: routed to ApplyPaymentReversalAsync after the order checks.
                paymentStatus = PaymentStatus.Refunded;
                return true;
            case "pending":
            case "in_process":
            case "in_mediation":
                paymentStatus = PaymentStatus.Pending;
                return true;
            default:
                paymentStatus = default;
                return false;
        }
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
            or OrderConcurrencyException;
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
