using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/mercadopago")]
public class MercadoPagoWebhookController : ControllerBase
{
    private const string MercadoPagoProvider = "MercadoPago";

    private readonly IWebhookEventRepository _webhookEventRepository;
    private readonly PosSettings _posSettings;
    private readonly ILogger<MercadoPagoWebhookController> _logger;

    public MercadoPagoWebhookController(
        IWebhookEventRepository webhookEventRepository,
        PosSettings posSettings,
        ILogger<MercadoPagoWebhookController> logger)
    {
        _webhookEventRepository = webhookEventRepository;
        _posSettings = posSettings;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Receive()
    {
        if (!_posSettings.MercadoPago.Enabled)
        {
            _logger.LogWarning("MercadoPago webhook ignored: provider disabled by configuration.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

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

        var webhookEvent = new WebhookEvent(
            Guid.NewGuid(),
            MercadoPagoProvider,
            notification.PaymentId,
            rawBody,
            DateTime.UtcNow);

        var stored = await _webhookEventRepository.AddAsync(webhookEvent);

        if (stored)
        {
            _logger.LogInformation("Stored MercadoPago webhook event for {ProviderReference}.", notification.PaymentId);
        }
        else
        {
            _logger.LogDebug("Duplicate MercadoPago webhook event ignored for {ProviderReference}.", notification.PaymentId);
        }

        return Ok();
    }

    private bool IsValidSignature(string webhookSecret, string rawBody)
    {
        var signatureHeader = Request.Headers["x-signature"].ToString();
        var requestId = Request.Headers["x-request-id"].ToString();

        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        if (!TryParseSignatureHeader(signatureHeader, out var ts, out var providedSignature))
        {
            return false;
        }

        var parts = new List<string>();
        var dataId = Request.Query["data.id"].ToString().Trim();

        if (!string.IsNullOrWhiteSpace(dataId))
            parts.Add($"id:{dataId.ToLowerInvariant()}");

        if (!string.IsNullOrWhiteSpace(requestId))
            parts.Add($"request-id:{requestId}");

        parts.Add($"ts:{ts}");

        var manifest = string.Join(';', parts) + ";";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(webhookSecret));
        var computedSignature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest)))
            .ToLowerInvariant();

        return FixedTimeEquals(providedSignature, computedSignature);
    }

    private static bool TryParseSignatureHeader(string header, out string timestamp, out string signature)
    {
        timestamp = "";
        signature = "";

        if (string.IsNullOrWhiteSpace(header))
            return false;

        var parts = header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            var separatorIndex = part.IndexOf('=');
            if (separatorIndex <= 0)
                continue;

            var name = part[..separatorIndex].Trim();
            var value = part[(separatorIndex + 1)..].Trim();

            if (string.Equals(name, "ts", StringComparison.OrdinalIgnoreCase))
                timestamp = value;
            else if (string.Equals(name, "v1", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "sha256", StringComparison.OrdinalIgnoreCase))
                signature = value;
        }

        return !string.IsNullOrWhiteSpace(timestamp) && !string.IsNullOrWhiteSpace(signature);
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

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);

        return leftBytes.Length == rightBytes.Length
            && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private sealed record MercadoPagoWebhookNotification(string? Topic, string? Action, string? PaymentId);
}
