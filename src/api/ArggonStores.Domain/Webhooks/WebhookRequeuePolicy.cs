using System.Text.Json;

namespace ArggonStores.Domain.Webhooks;

/// <summary>
/// #845 (Security P3 follow-up of #823): limits on requeuing a stored webhook event when a
/// new delivery arrives for the same payment. MercadoPago's signature does not cover the
/// body, so a replayed signed request with a tweaked body must not be able to requeue the
/// event without bound.
/// </summary>
public static class WebhookRequeuePolicy
{
    /// <summary>Webhook bodies above this size are rejected (413) before parsing.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary>
    /// Identity of a delivery: the notification <c>id</c> plus <c>action</c>, not the raw bytes,
    /// so whitespace or key-order changes are the same delivery. Falls back to the raw payload
    /// when it is not a JSON object.
    /// </summary>
    public static string DeliveryKey(string rawPayload)
    {
        try
        {
            using var document = JsonDocument.Parse(rawPayload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return rawPayload;
            }

            var id = root.TryGetProperty("id", out var idElement)
                ? idElement.ValueKind == JsonValueKind.String ? idElement.GetString()?.Trim() : idElement.GetRawText()
                : null;
            var action = root.TryGetProperty("action", out var actionElement) && actionElement.ValueKind == JsonValueKind.String
                ? actionElement.GetString()?.Trim().ToLowerInvariant()
                : null;

            return $"{id}|{action}";
        }
        catch (JsonException)
        {
            return rawPayload;
        }
    }
}

/// <summary>Result of <c>IWebhookEventRepository.RequeueOnNewDeliveryAsync</c> (#845).</summary>
public enum WebhookRequeueResult
{
    /// <summary>No stored event for this store, or it is Failed (dead-lettered): nothing changed.</summary>
    NotEligible,

    /// <summary>Same delivery (same notification id + action) as the stored one: deduped.</summary>
    Duplicate,

    /// <summary>A requeue is already pending (Pending row, or deferred while Processing): coalesced, nothing written.</summary>
    Coalesced,

    /// <summary>The Processed event is Pending again (deferred to the end of the cooldown when inside it).</summary>
    Requeued,

    /// <summary>The event is Processing: flagged to be requeued when that worker finishes. The lease is untouched.</summary>
    Deferred,

    /// <summary>
    /// The per-event cap is reached: requeued (or flagged) at the slower
    /// <see cref="WebhookRequeueOptions.CappedInterval"/>. Never dropped, so a refund or
    /// chargeback is still processed; the cap resets when MP reports a new payment state.
    /// </summary>
    Throttled,

    /// <summary>Lost the optimistic write to concurrent workers three times; the delivery was not applied.</summary>
    Contended,
}
