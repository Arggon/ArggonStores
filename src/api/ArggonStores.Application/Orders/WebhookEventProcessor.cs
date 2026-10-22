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
            await _webhookEventRepository.SaveAsync(cancellationToken);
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

        var order = await _orderService.GetOrderEntityByIdAsync(orderId, cancellationToken);

        if (order is null)
        {
            var reason = $"MercadoPago payment references unknown order {orderId}.";
            await MarkFailedPermanentlyAsync(webhookEvent, reason, cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure(reason);
        }

        // Security #723: the payment truth must belong to THIS store and THIS order.
        // Any mismatch is a permanent, logged rejection; the order is never touched.
        var verificationFailure = await VerifyPaymentAgainstOrderAsync(
            webhookEvent, storeId, payment, order, cancellationToken);
        if (verificationFailure is not null)
        {
            _logger.LogWarning(
                "Rejected MercadoPago payment {ProviderReference} for order {OrderId} of store {StoreId}: {Reason}",
                webhookEvent.ProviderReference,
                orderId,
                storeId,
                verificationFailure);
            await MarkFailedPermanentlyAsync(webhookEvent, $"Rejected: {verificationFailure}", cancellationToken);
            return WebhookEventProcessingResult.PermanentFailure($"Rejected: {verificationFailure}");
        }

        // Idempotency: a re-delivered approval for an order that is already paid is a
        // no-op (no second sale, no second stock deduction, no state rewrite).
        if (mappedPaymentStatus == PaymentStatus.Paid && order.Status == EcommerceOrderStatus.Paid)
        {
            _logger.LogInformation(
                "Order {OrderId} is already paid; MercadoPago event {ProviderReference} acknowledged without changes.",
                orderId,
                webhookEvent.ProviderReference);
            webhookEvent.MarkProcessed();
            await _webhookEventRepository.SaveAsync(cancellationToken);
            return WebhookEventProcessingResult.Processed;
        }

        _logger.LogInformation(
            "Updating order {OrderId} to payment status {DomainStatus} for {ProviderReference}.",
            orderId,
            mappedPaymentStatus,
            webhookEvent.ProviderReference);

        await _orderService.UpdatePaymentStatusAsync(orderId, webhookEvent.ProviderReference, mappedPaymentStatus.ToString(), cancellationToken);

        webhookEvent.MarkProcessed();
        await _webhookEventRepository.SaveAsync(cancellationToken);

        _logger.LogInformation(
            "MercadoPago webhook event processed for {ProviderReference}.",
            webhookEvent.ProviderReference);

        return WebhookEventProcessingResult.Processed;
    }

    private async Task<string?> VerifyPaymentAgainstOrderAsync(
        WebhookEvent webhookEvent,
        Guid storeId,
        MercadoPagoPaymentDetails payment,
        EcommerceOrder order,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(payment.Id)
            && !string.Equals(payment.Id.Trim(), webhookEvent.ProviderReference.Trim(), StringComparison.Ordinal))
        {
            return $"payment id '{payment.Id}' does not match notified id '{webhookEvent.ProviderReference}'.";
        }

        if (order.StoreId != storeId)
        {
            return $"order belongs to another store ({order.StoreId}).";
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

        if (payment.TransactionAmount is not { } amount || amount != order.Total)
        {
            return $"payment amount {payment.TransactionAmount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"} does not equal order total {order.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)}.";
        }

        if (!string.Equals(payment.CurrencyId?.Trim(), _expectedCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return $"payment currency '{payment.CurrencyId}' is not '{_expectedCurrency}'.";
        }

        return null;
    }

    private async Task MarkFailedPermanentlyAsync(WebhookEvent webhookEvent, string reason, CancellationToken cancellationToken)
    {
        _logger.LogWarning(
            "Marking MercadoPago webhook event as failed permanently for {ProviderReference}: {Reason}",
            webhookEvent.ProviderReference,
            reason);

        webhookEvent.MarkFailed(reason);
        await _webhookEventRepository.SaveAsync(cancellationToken);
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
            or InsufficientStockException;
    }
}
