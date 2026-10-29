using ArggonStores.Domain.Webhooks;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks/mercadopago")]
public class MercadoPagoWebhookController : ControllerBase
{
    private const string MercadoPagoProvider = "MercadoPago";

    /// <summary>
    /// Maximum age (and clock-skew allowance) of the signed <c>ts</c> (Security P2-6).
    /// 24 hours, not minutes: MercadoPago re-delivers with the ORIGINAL signature after
    /// an outage on our side, and a short window would leave paid orders pending. A
    /// replay inside the window is harmless: the webhook is only a trigger (status,
    /// amount, currency and collector are re-fetched from MP with the store's token),
    /// the body id must equal the signed id, and the inbox dedupes on the payment id.
    /// Outages longer than 24 h are covered by the reconcile follow-up issue.
    /// </summary>
    internal static readonly TimeSpan SignatureMaxAge = TimeSpan.FromHours(24);

    private readonly IWebhookEventRepository _webhookEventRepository;
    private readonly IStoreMercadoPagoResolver _storeMercadoPagoResolver;
    private readonly IStoreSettingsRepository _storeSettingsRepository;
    private readonly ITenantContext _tenantContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MercadoPagoWebhookController> _logger;

    public MercadoPagoWebhookController(
        IWebhookEventRepository webhookEventRepository,
        IStoreMercadoPagoResolver storeMercadoPagoResolver,
        IStoreSettingsRepository storeSettingsRepository,
        ITenantContext tenantContext,
        TimeProvider timeProvider,
        ILogger<MercadoPagoWebhookController> logger)
    {
        _timeProvider = timeProvider;
        _webhookEventRepository = webhookEventRepository;
        _storeMercadoPagoResolver = storeMercadoPagoResolver;
        _storeSettingsRepository = storeSettingsRepository;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    [HttpPost]
    // Deliberately generous per-IP flood cap (100/min, task-decide-rate-limiting-for-
    // mercadopago-webhook-endpoint): legitimate MercadoPago re-deliveries stay far below
    // it, so payment reconciliation is never disturbed; floods get 429 and the provider
    // re-delivers later. Signature validation below remains the PRIMARY defense — a
    // request that passes the limiter is still untrusted until the HMAC check succeeds.
    [EnableRateLimiting(RateLimitPolicies.Webhook)]
    // #845: MP notifications are a few hundred bytes; cap the body (default is 30 MB) so a
    // replayed signed request cannot write huge payloads. Enforced by the server limit and,
    // for hosts without that feature, by the bounded read below.
    [RequestSizeLimit(WebhookRequeuePolicy.MaxBodyBytes)]
    public async Task<IActionResult> Receive()
    {
        if (Request.ContentLength > WebhookRequeuePolicy.MaxBodyBytes)
        {
            _logger.LogWarning("MercadoPago webhook rejected: body larger than {MaxBodyBytes} bytes.", WebhookRequeuePolicy.MaxBodyBytes);
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var rawBody = await ReadBodyAsync(Request.Body, WebhookRequeuePolicy.MaxBodyBytes, HttpContext.RequestAborted);
        if (rawBody is null)
        {
            _logger.LogWarning("MercadoPago webhook rejected: body larger than {MaxBodyBytes} bytes.", WebhookRequeuePolicy.MaxBodyBytes);
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        MercadoPagoWebhookNotification? notification;
        try
        {
            notification = ParseNotification(rawBody);
        }
        catch (JsonException)
        {
            _logger.LogWarning("MercadoPago webhook rejected: malformed JSON body.");
            return BadRequest();
        }

        // Resolve the owning store before touching the event store (design D4): the
        // `cliente` notification-URL parameter is authoritative when present; otherwise
        // the payload `user_id` is matched against StoreSettings. A store that cannot be
        // resolved (including a store without configured credentials) behaves as
        // MercadoPago disabled and responds 503 with no event recorded.
        var resolution = await ResolveStoreAsync(notification);
        if (resolution is null)
        {
            _logger.LogWarning("MercadoPago webhook ignored: store could not be resolved.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var (storeId, credentials) = resolution.Value;

        var webhookSecret = credentials.WebhookSecret?.Trim();
        if (string.IsNullOrWhiteSpace(webhookSecret))
        {
            _logger.LogError("MercadoPago webhook secret is not configured for store {StoreId}.", storeId);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (!IsValidSignature(webhookSecret, rawBody, out var signedTimestamp))
        {
            return Forbid();
        }

        // Replay protection (Security P2-6): a valid signature only vouches for the
        // query data.id and ts in its manifest. Reject stale signatures, and reject a
        // body whose payment id differs from the signed one.
        if (!IsFresh(signedTimestamp))
        {
            _logger.LogWarning(
                "MercadoPago webhook rejected for store {StoreId}: signature timestamp outside the {MaxAgeHours}-hour window.",
                storeId,
                SignatureMaxAge.TotalHours);
            return Forbid();
        }

        if (!string.IsNullOrWhiteSpace(notification?.PaymentId))
        {
            var signedDataId = Request.Query["data.id"].ToString().Trim();
            if (!string.Equals(signedDataId, notification.PaymentId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "MercadoPago webhook rejected for store {StoreId}: body payment id is not the signed data.id.",
                    storeId);
                return Forbid();
            }
        }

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
            DateTime.UtcNow,
            storeId);

        // Ack-budget (design 5.4 / spec payment-webhook-inbox): the whole request path is a
        // single lightweight insert — store resolution + HMAC + one SaveChanges — with no
        // downstream payment work in the request, so bursts stay well inside the provider's
        // 22 s window. Persistence failures are never silently acked: the repository only
        // swallows the dedup unique-violation (the event is already stored, so 200 is
        // correct); any other DbUpdateException propagates and the provider receives an
        // error status to retry.
        var stored = await _webhookEventRepository.AddAsync(webhookEvent);

        if (stored)
        {
            _logger.LogInformation(
                "Stored MercadoPago webhook event for {ProviderReference} of store {StoreId}.",
                notification.PaymentId,
                storeId);
        }
        else
        {
            var requeue = await _webhookEventRepository.RequeueOnNewDeliveryAsync(webhookEvent);
            switch (requeue)
            {
                case WebhookRequeueResult.Requeued:
                case WebhookRequeueResult.Deferred:
                    // #823: a later notification for the same payment id (refund, chargeback,
                    // mediation, partial refund): the stored event is processed again (#845:
                    // after the cooldown, or once the in-flight worker finishes).
                    _logger.LogInformation(
                        "Requeued MercadoPago webhook event for {ProviderReference} of store {StoreId} on a new delivery ({Result}).",
                        notification.PaymentId,
                        storeId,
                        requeue);
                    break;
                case WebhookRequeueResult.Throttled:
                    _logger.LogWarning(
                        "MercadoPago webhook event for {ProviderReference} of store {StoreId} is at its requeue cap; new delivery throttled, not dropped.",
                        notification.PaymentId,
                        storeId);
                    break;
                case WebhookRequeueResult.Contended:
                    _logger.LogWarning(
                        "MercadoPago webhook delivery for {ProviderReference} of store {StoreId} was dropped after repeated concurrent updates of the stored event.",
                        notification.PaymentId,
                        storeId);
                    break;
                case WebhookRequeueResult.NotEligible:
                    // #864: one Warning line, no stack trace (a Failed event is left for the
                    // operator's manual requeue, see docs/runbooks/requeue-failed-webhook-event.md).
                    _logger.LogWarning(
                        "Duplicate MercadoPago webhook delivery for {ProviderReference} of store {StoreId}: the stored event is Failed (or missing) and was not requeued (see docs/runbooks/requeue-failed-webhook-event.md).",
                        notification.PaymentId,
                        storeId);
                    break;
                default: // Duplicate, Coalesced (requeue already pending): routine MP redelivery.
                    _logger.LogDebug(
                        "Duplicate MercadoPago webhook event ignored for {ProviderReference} of store {StoreId} ({Result}).",
                        notification.PaymentId,
                        storeId,
                        requeue);
                    break;
            }
        }

        return Ok();
    }

    /// <summary>
    /// Resolves the store that owns an incoming notification (design D4):
    /// <list type="number">
    /// <item>The <c>cliente</c> query parameter on the notification URL is authoritative when it
    /// parses to a store id — that store owns the event, and a store without configured
    /// credentials resolves to <see langword="null"/> (MercadoPago disabled, 503).</item>
    /// <item>Otherwise the payload <c>user_id</c> is matched against
    /// <see cref="StoreSettings.MercadoPagoUserId"/>/<see cref="StoreSettings.MercadoPagoCollectorId"/>.</item>
    /// </list>
    /// </summary>
    private async Task<(Guid StoreId, StoreMercadoPagoCredentials Credentials)?> ResolveStoreAsync(MercadoPagoWebhookNotification? notification)
    {
        var cliente = Request.Query["cliente"].ToString().Trim();
        if (Guid.TryParse(cliente, out var storeIdFromQuery))
        {
            // Store known from cliente — RunAs that store before StoreSettings (ITenantScoped).
            // Do not use RunAsPlatform here; platform is only for the cross-store user_id lookup.
            using (_tenantContext.RunAs(storeIdFromQuery, "webhook-resolve-store-by-cliente"))
            {
                var credentials = await _storeMercadoPagoResolver.ResolveAsync(storeIdFromQuery);
                return credentials is null ? null : (storeIdFromQuery, credentials);
            }
        }

        if (string.IsNullOrWhiteSpace(notification?.UserId))
        {
            return null;
        }

        // ADR-0008 / #1006 S2: StoreSettings is filtered; anonymous webhook resolution
        // must elevate to platform only to match collector/user id across stores.
        Guid? storeIdFromUser;
        using (_tenantContext.RunAsPlatform("webhook-resolve-store-by-mp-user"))
        {
            storeIdFromUser = await _storeSettingsRepository.FindStoreIdByMercadoPagoUserAsync(notification.UserId);
        }
        if (storeIdFromUser is null)
        {
            return null;
        }

        // Once the store is known, resolve credentials under that store (not platform).
        using (_tenantContext.RunAs(storeIdFromUser.Value, "webhook-resolve-credentials-after-user-id"))
        {
            var userCredentials = await _storeMercadoPagoResolver.ResolveAsync(storeIdFromUser.Value);
            return userCredentials is null ? null : (storeIdFromUser.Value, userCredentials);
        }
    }

    private bool IsFresh(string signedTimestamp)
    {
        if (!long.TryParse(signedTimestamp, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var raw))
        {
            return false;
        }

        // MercadoPago documents ts in seconds; accept milliseconds too.
        DateTimeOffset signedAt;
        try
        {
            signedAt = raw > 100_000_000_000L
                ? DateTimeOffset.FromUnixTimeMilliseconds(raw)
                : DateTimeOffset.FromUnixTimeSeconds(raw);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        var age = _timeProvider.GetUtcNow() - signedAt;
        return age.Duration() <= SignatureMaxAge;
    }

    private bool IsValidSignature(string webhookSecret, string rawBody, out string signedTimestamp)
    {
        signedTimestamp = string.Empty;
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
        signedTimestamp = ts;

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

    /// <summary>Reads the body as UTF-8, or returns null once it exceeds <paramref name="maxBytes"/> (#845).</summary>
    private static async Task<string?> ReadBodyAsync(Stream body, int maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        try
        {
            while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // #914: a chunked body (no Content-Length) trips the server's MaxRequestBodySize
            // mid-read; treat it like the bounded-read overflow so the caller answers 413.
            return null;
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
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

        string? userId = null;
        if (root.TryGetProperty("user_id", out var userIdElement))
        {
            userId = userIdElement.ValueKind switch
            {
                JsonValueKind.String => userIdElement.GetString(),
                JsonValueKind.Number => userIdElement.GetRawText(),
                _ => null
            };
        }

        return new MercadoPagoWebhookNotification(topic, action, paymentId, userId);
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

    private sealed record MercadoPagoWebhookNotification(string? Topic, string? Action, string? PaymentId, string? UserId);
}
