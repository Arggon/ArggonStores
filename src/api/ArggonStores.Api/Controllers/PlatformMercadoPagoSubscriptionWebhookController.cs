using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Webhooks;
using ArggonStores.Infrastructure.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Platform subscription webhooks (#973 Slice 3b / PD2). Distinct from shopper
/// <see cref="MercadoPagoWebhookController"/>. ADR-0008: HMAC → parse → re-fetch →
/// bind store via MpPreapprovalId → all writes under <c>RunAs(storeId)</c>.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/webhooks/mercadopago/subscription")]
public sealed class PlatformMercadoPagoSubscriptionWebhookController : ControllerBase
{
    internal static readonly TimeSpan SignatureMaxAge = TimeSpan.FromHours(24);

    private readonly IWebhookEventRepository _inbox;
    private readonly IPlatformMercadoPagoClient _platformMp;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionPlanRepository _plans;
    private readonly IApplySubscriptionPayment _apply;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenant;
    private readonly PlatformMercadoPagoOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<PlatformMercadoPagoSubscriptionWebhookController> _logger;

    public PlatformMercadoPagoSubscriptionWebhookController(
        IWebhookEventRepository inbox,
        IPlatformMercadoPagoClient platformMp,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionPlanRepository plans,
        IApplySubscriptionPayment apply,
        IStoreSubscriptionAccessCache accessCache,
        IUnitOfWork unitOfWork,
        ITenantContext tenant,
        IOptions<PlatformMercadoPagoOptions> options,
        TimeProvider clock,
        ILogger<PlatformMercadoPagoSubscriptionWebhookController> logger)
    {
        _inbox = inbox;
        _platformMp = platformMp;
        _subscriptions = subscriptions;
        _plans = plans;
        _apply = apply;
        _accessCache = accessCache;
        _unitOfWork = unitOfWork;
        _tenant = tenant;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Webhook)]
    [RequestSizeLimit(WebhookRequeuePolicy.MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > WebhookRequeuePolicy.MaxBodyBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge);

        var rawBody = await ReadBodyAsync(Request.Body, WebhookRequeuePolicy.MaxBodyBytes, cancellationToken);
        if (rawBody is null)
            return StatusCode(StatusCodes.Status413PayloadTooLarge);

        var webhookSecret = _options.WebhookSecret?.Trim();
        if (string.IsNullOrWhiteSpace(webhookSecret))
        {
            _logger.LogError("Platform MercadoPago subscription webhook secret is not configured.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        // 1) HMAC first (ADR-0008 order).
        if (!IsValidSignature(webhookSecret, out var signedTimestamp))
            return Forbid();

        if (!IsFresh(signedTimestamp))
        {
            _logger.LogWarning(
                "Platform subscription webhook rejected: signature timestamp outside the {MaxAgeHours}-hour window.",
                SignatureMaxAge.TotalHours);
            return Forbid();
        }

        // 2) Parse topic + resource id only.
        if (!TryParseTopicAndId(rawBody, out var topic, out var resourceId))
            return BadRequest();

        var signedDataId = Request.Query["data.id"].ToString().Trim();
        if (!string.IsNullOrWhiteSpace(resourceId)
            && !string.IsNullOrWhiteSpace(signedDataId)
            && !string.Equals(signedDataId, resourceId, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Platform subscription webhook rejected: body id is not the signed data.id.");
            return Forbid();
        }

        if (!PlatformSubscriptionWebhookMatrix.AllowlistedTopics.Contains(topic))
        {
            // T-wh-10: preapproval_plan / payment / anything else → 200 no-op.
            _logger.LogDebug("Platform subscription webhook no-op for non-allowlisted topic {Topic}", topic);
            return Ok();
        }

        var now = _clock.GetUtcNow().UtcDateTime;

        // 3) Re-fetch BEFORE opening a write transaction (no lock across MP HTTP).
        if (string.Equals(topic, "subscription_authorized_payment", StringComparison.OrdinalIgnoreCase))
        {
            var payment = await _platformMp.GetAuthorizedPaymentAsync(resourceId, cancellationToken);
            if (payment is null)
            {
                _logger.LogWarning("Platform subscription webhook: authorized_payment not found upstream (idLen={IdLen})", resourceId.Length);
                return Ok();
            }

            return await ProcessAuthorizedPaymentAsync(payment, rawBody, resourceId, now, cancellationToken);
        }

        // subscription_preapproval
        var get = await _platformMp.GetPreapprovalAsync(resourceId, cancellationToken);
        var preapproval = get.SnapshotOrNull();
        if (preapproval is null)
        {
            _logger.LogWarning(
                "Platform subscription webhook: preapproval not found or malformed upstream (idLen={IdLen}, outcome={Outcome})",
                resourceId.Length,
                get.GetType().Name);
            return Ok();
        }

        return await ProcessPreapprovalAsync(preapproval, rawBody, resourceId, now, cancellationToken);
    }

    private async Task<IActionResult> ProcessAuthorizedPaymentAsync(
        PlatformPaymentSnapshot payment,
        string rawBody,
        string resourceId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        Guid? storeId;
        using (_tenant.RunAsPlatform("subscription-webhook-resolve-preapproval"))
        {
            storeId = await _subscriptions.FindStoreIdByMpPreapprovalIdAsync(payment.PreapprovalId, cancellationToken);
        }

        if (storeId is null)
        {
            // Unknown preapproval + valid signature → 200 no side effects.
            _logger.LogWarning(
                "Platform subscription webhook: no store for preapproval (payment {PaymentId})",
                payment.Id);
            return Ok();
        }

        using (_tenant.RunAs(storeId.Value, "subscription-webhook-apply-payment"))
        {
            var applied = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var inserted = await _inbox.TryInsertPlatformSubscriptionInboxAsync(
                    resourceId, rawBody, nowUtc, ct);
                if (!inserted)
                    return false; // duplicate → skip side effects

                var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId.Value, ct);
                if (sub is null)
                    return false;

                decimal? expected = null;
                var plan = await _plans.GetByIdAsync(sub.PlanId, ct);
                if (plan is not null)
                    expected = plan.AmountArs;

                await _apply.ApplyAuthorizedPaymentAsync(sub, payment, expected, nowUtc, ct);
                return true;
            }, cancellationToken);
            if (applied)
                _accessCache.Invalidate(storeId.Value);
        }

        return Ok();
    }

    private async Task<IActionResult> ProcessPreapprovalAsync(
        PlatformPreapprovalSnapshot preapproval,
        string rawBody,
        string resourceId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        Guid? storeId;
        using (_tenant.RunAsPlatform("subscription-webhook-resolve-preapproval"))
        {
            storeId = await _subscriptions.FindStoreIdByMpPreapprovalIdAsync(preapproval.Id, cancellationToken);
        }

        if (storeId is null)
        {
            _logger.LogWarning("Platform subscription webhook: no store for preapproval {PreapprovalId}", preapproval.Id);
            return Ok();
        }

        using (_tenant.RunAs(storeId.Value, "subscription-webhook-apply-preapproval"))
        {
            var applied = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var inserted = await _inbox.TryInsertPlatformSubscriptionInboxAsync(
                    resourceId, rawBody, nowUtc, ct);
                if (!inserted)
                    return false;

                var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId.Value, ct);
                if (sub is null)
                    return false;

                await _apply.ApplyPreapprovalAsync(sub, preapproval, nowUtc, ct);
                return true;
            }, cancellationToken);
            if (applied)
                _accessCache.Invalidate(storeId.Value);
        }

        return Ok();
    }

    private bool IsFresh(string signedTimestamp)
    {
        if (!long.TryParse(signedTimestamp, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var raw))
            return false;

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

        var age = _clock.GetUtcNow() - signedAt;
        return age.Duration() <= SignatureMaxAge;
    }

    private bool IsValidSignature(string webhookSecret, out string signedTimestamp)
    {
        signedTimestamp = string.Empty;
        var signatureHeader = Request.Headers["x-signature"].ToString();
        var requestId = Request.Headers["x-request-id"].ToString();
        if (string.IsNullOrWhiteSpace(signatureHeader))
            return false;
        if (!TryParseSignatureHeader(signatureHeader, out var ts, out var providedSignature))
            return false;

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
        var computed = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();
        return FixedTimeEquals(providedSignature, computed);
    }

    private static bool TryParseSignatureHeader(string header, out string timestamp, out string signature)
    {
        timestamp = "";
        signature = "";
        if (string.IsNullOrWhiteSpace(header))
            return false;
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            var name = part[..eq].Trim();
            var value = part[(eq + 1)..].Trim();
            if (string.Equals(name, "ts", StringComparison.OrdinalIgnoreCase))
                timestamp = value;
            else if (string.Equals(name, "v1", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(name, "sha256", StringComparison.OrdinalIgnoreCase))
                signature = value;
        }
        return !string.IsNullOrWhiteSpace(timestamp) && !string.IsNullOrWhiteSpace(signature);
    }

    private static bool FixedTimeEquals(string a, string b)
    {
        var ba = Encoding.UTF8.GetBytes(a.ToLowerInvariant());
        var bb = Encoding.UTF8.GetBytes(b.ToLowerInvariant());
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    private static bool TryParseTopicAndId(string rawBody, out string topic, out string resourceId)
    {
        topic = "";
        resourceId = "";
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(rawBody) ? "{}" : rawBody);
            var root = doc.RootElement;
            if (root.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String)
                topic = typeEl.GetString() ?? "";
            else if (root.TryGetProperty("topic", out var topicEl) && topicEl.ValueKind == JsonValueKind.String)
                topic = topicEl.GetString() ?? "";
            else if (root.TryGetProperty("action", out var actionEl) && actionEl.ValueKind == JsonValueKind.String)
            {
                // e.g. "payment.created" — not used for allowlist; prefer type/topic.
                topic = actionEl.GetString() ?? "";
            }

            if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("id", out var idEl))
            {
                resourceId = idEl.ValueKind == JsonValueKind.Number
                    ? idEl.GetRawText()
                    : (idEl.GetString() ?? "");
            }
            else if (root.TryGetProperty("id", out var topId))
            {
                resourceId = topId.ValueKind == JsonValueKind.Number
                    ? topId.GetRawText()
                    : (topId.GetString() ?? "");
            }

            return !string.IsNullOrWhiteSpace(topic) && !string.IsNullOrWhiteSpace(resourceId);
        }
        catch (JsonException)
        {
            return false;
        }
    }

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
                    return null;
                buffer.Write(chunk, 0, read);
            }
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return null;
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
