using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/mercadopago")]
public class MercadoPagoWebhookController : ControllerBase
{
    private const string MercadoPagoProvider = "MercadoPago";
    private static readonly ConcurrentDictionary<string, byte> InFlightNotifications = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly PosSettings _posSettings;
    private readonly ILogger<MercadoPagoWebhookController> _logger;

    public MercadoPagoWebhookController(
        IHttpClientFactory httpClientFactory,
        IServiceScopeFactory serviceScopeFactory,
        PosSettings posSettings,
        ILogger<MercadoPagoWebhookController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _serviceScopeFactory = serviceScopeFactory;
        _posSettings = posSettings;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Receive()
    {
        var webhookSecret = _posSettings.MercadoPago.WebhookSecret?.Trim();
        if (string.IsNullOrWhiteSpace(webhookSecret))
        {
            _logger.LogError("MercadoPago webhook secret is not configured.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        Request.EnableBuffering();

        string rawBody;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            rawBody = await reader.ReadToEndAsync();
            Request.Body.Position = 0;
        }

        if (!IsValidSignature(webhookSecret, rawBody))
        {
            return Forbid();
        }

        var notification = ParseNotification(rawBody);
        if (notification is null
            || !string.Equals(notification.Topic, "payment", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(notification.PaymentId)
            || !IsSupportedAction(notification.Action))
        {
            return Ok();
        }

        _ = Task.Run(async () =>
        {
            if (!InFlightNotifications.TryAdd(notification.PaymentId, 0))
            {
                return;
            }

            try
            {
                await ProcessNotificationAsync(notification.PaymentId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process MercadoPago webhook for payment {PaymentId}.", notification.PaymentId);
            }
            finally
            {
                InFlightNotifications.TryRemove(notification.PaymentId, out _);
            }
        });

        return Ok();
    }

    private async Task ProcessNotificationAsync(string paymentId)
    {
        var paymentDetails = await GetPaymentDetailsAsync(paymentId);
        if (paymentDetails is null
            || string.IsNullOrWhiteSpace(paymentDetails.ExternalReference)
            || !Guid.TryParse(paymentDetails.ExternalReference, out var orderId)
            || !TryMapPaymentStatus(paymentDetails.Status, out var mappedPaymentStatus))
        {
            return;
        }

        await using var scope = _serviceScopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var orderService = scope.ServiceProvider.GetRequiredService<OrderService>();

        var order = await context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.PaymentTransactions)
            .SingleOrDefaultAsync(o => o.Id == orderId);

        if (order is null)
        {
            _logger.LogWarning("MercadoPago webhook referenced unknown order {OrderId} for payment {PaymentId}.", orderId, paymentId);
            return;
        }

        var duplicate = order.PaymentTransactions.Any(t =>
            string.Equals(t.Provider, MercadoPagoProvider, StringComparison.OrdinalIgnoreCase)
            && string.Equals(t.ProviderReference, paymentId, StringComparison.Ordinal)
            && t.Status == mappedPaymentStatus);

        if (duplicate)
        {
            return;
        }

        await orderService.UpdatePaymentStatusAsync(orderId, paymentId, mappedPaymentStatus.ToString());
    }

    private async Task<MercadoPagoPaymentResponse?> GetPaymentDetailsAsync(string paymentId)
    {
        var client = _httpClientFactory.CreateClient(MercadoPagoProvider);
        using var response = await client.GetAsync($"/v1/payments/{Uri.EscapeDataString(paymentId)}");

        if (!response.IsSuccessStatusCode)
        {
            var responseContent = await response.Content.ReadAsStringAsync();
            _logger.LogWarning(
                "MercadoPago payment lookup failed for payment {PaymentId}: {StatusCode} {ReasonPhrase}. {ResponseContent}",
                paymentId,
                (int)response.StatusCode,
                response.ReasonPhrase,
                responseContent);
            return null;
        }

        await using var responseStream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<MercadoPagoPaymentResponse>(responseStream, SerializerOptions);
    }

    private bool IsValidSignature(string webhookSecret, string rawBody)
    {
        var timestamp = Request.Headers["x-timestamp"].ToString();
        var signatureHeader = Request.Headers["x-signature"].ToString();

        if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        var providedSignature = ExtractSignature(signatureHeader);
        if (string.IsNullOrWhiteSpace(providedSignature))
        {
            return false;
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(webhookSecret));
        var payload = Encoding.UTF8.GetBytes(string.Concat(timestamp, rawBody));
        var computedSignature = Convert.ToHexString(hmac.ComputeHash(payload)).ToLowerInvariant();

        return FixedTimeEquals(providedSignature, computedSignature);
    }

    private static MercadoPagoWebhookNotification? ParseNotification(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return null;
        }

        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement;

        string? topic = null;
        if (root.TryGetProperty("topic", out var topicElement))
        {
            topic = topicElement.GetString();
        }
        else if (root.TryGetProperty("type", out var typeElement))
        {
            topic = typeElement.GetString();
        }

        string? action = null;
        if (root.TryGetProperty("action", out var actionElement))
        {
            action = actionElement.GetString();
        }

        string? paymentId = null;
        if (root.TryGetProperty("data", out var dataElement)
            && dataElement.ValueKind == JsonValueKind.Object
            && dataElement.TryGetProperty("id", out var paymentIdElement))
        {
            paymentId = paymentIdElement.ValueKind switch
            {
                JsonValueKind.String => paymentIdElement.GetString(),
                JsonValueKind.Number => paymentIdElement.GetRawText(),
                _ => null
            };
        }

        return new MercadoPagoWebhookNotification(topic, action, paymentId);
    }

    private static bool IsSupportedAction(string? action)
    {
        return string.Equals(action, "payment.created", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "payment.updated", StringComparison.OrdinalIgnoreCase);
    }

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

    private static string? ExtractSignature(string signatureHeader)
    {
        var parts = signatureHeader.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            var separatorIndex = part.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var name = part[..separatorIndex].Trim();
            if (string.Equals(name, "v1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "sha256", StringComparison.OrdinalIgnoreCase))
            {
                return part[(separatorIndex + 1)..].Trim();
            }
        }

        return signatureHeader.Trim();
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);

        return leftBytes.Length == rightBytes.Length
            && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private sealed record MercadoPagoWebhookNotification(string? Topic, string? Action, string? PaymentId);

    private sealed class MercadoPagoPaymentResponse
    {
        [JsonPropertyName("external_reference")]
        public string? ExternalReference { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }
    }
}
