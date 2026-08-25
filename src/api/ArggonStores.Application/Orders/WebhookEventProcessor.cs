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
    private readonly ILogger<WebhookEventProcessor> _logger;

    public WebhookEventProcessor(
        IMercadoPagoPaymentReader paymentReader,
        IOrderService orderService,
        IWebhookEventRepository webhookEventRepository,
        ILogger<WebhookEventProcessor> logger)
    {
        _paymentReader = paymentReader;
        _orderService = orderService;
        _webhookEventRepository = webhookEventRepository;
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

    private static bool IsTransient(Exception ex)
    {
        if (ex is DomainValidationException validation)
        {
            return IsInsufficientStock(validation.Message);
        }

        return ex is HttpRequestException
            or TimeoutException
            or System.Net.Sockets.SocketException
            or DbUpdateException
            or System.Data.Common.DbException
            or DomainValidationException;
    }

    private static bool IsInsufficientStock(string message)
    {
        return message.Contains("Insufficient stock", StringComparison.OrdinalIgnoreCase);
    }
}
