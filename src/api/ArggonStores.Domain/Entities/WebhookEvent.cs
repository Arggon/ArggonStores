using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class WebhookEvent
{
    public WebhookEvent()
    {
    }

    public WebhookEvent(Guid id, string provider, string providerReference, string rawPayload, DateTime createdAt, Guid? storeId = null)
    {
        if (string.IsNullOrWhiteSpace(provider))
        {
            throw new DomainValidationException("Provider is required.");
        }

        if (string.IsNullOrWhiteSpace(providerReference))
        {
            throw new DomainValidationException("Provider reference is required.");
        }

        if (string.IsNullOrWhiteSpace(rawPayload))
        {
            throw new DomainValidationException("Raw payload is required.");
        }

        Id = id;
        Provider = provider;
        ProviderReference = providerReference;
        StoreId = storeId;
        RawPayload = rawPayload;
        Status = WebhookEventStatus.Pending;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string ProviderReference { get; private set; } = string.Empty;
    public Guid? StoreId { get; private set; }
    public string RawPayload { get; private set; } = string.Empty;
    public WebhookEventStatus Status { get; private set; }
    public int RetryCount { get; private set; }
    public DateTime? NextRetryAt { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    /// <summary>
    /// #845: requeues accepted from new deliveries since the last MP payment state change;
    /// past WebhookRequeueOptions.MaxRequeuesPerEvent the event is throttled.
    /// </summary>
    public int RequeueCount { get; private set; }

    /// <summary>
    /// #845: fingerprint of the MP payment truth fetched by the last processing (status,
    /// status_detail, refunded amount, date_last_updated). Comes from the MP API, never
    /// from the unsigned body, so a varied body cannot reset the requeue cap.
    /// </summary>
    public string? LastProviderState { get; private set; }

    /// <summary>Not persisted: the processing that just ran saw a new <see cref="LastProviderState"/>.</summary>
    public bool ProviderStateChanged { get; private set; }

    /// <summary>Records the fetched MP payment state; a change resets the requeue cap on save.</summary>
    public void RecordProviderState(string state)
    {
        if (!string.Equals(state, LastProviderState, StringComparison.Ordinal))
        {
            ProviderStateChanged = true;
            LastProviderState = state;
        }
    }

    /// <summary>
    /// #845: a new delivery arrived while the event was Processing. The in-flight lease is
    /// not taken over; when that worker saves a Processed outcome the event goes back to Pending.
    /// </summary>
    public bool RequeueRequested { get; private set; }

    /// <summary>
    /// Not persisted. The lease this worker claimed the event with (Security P3, #759):
    /// SaveOutcomeAsync only writes the outcome while the row is still Processing with
    /// this exact LockedUntil, so a worker whose lease expired and was reclaimed by
    /// another worker cannot overwrite the newer outcome.
    /// </summary>
    public DateTime? ClaimedLeaseUntil { get; private set; }

    /// <summary>Remembers the claimed lease (see <see cref="ClaimedLeaseUntil"/>).</summary>
    public void RecordClaim(DateTime lockedUntil)
    {
        ClaimedLeaseUntil = TruncateToMicroseconds(lockedUntil);
    }

    /// <summary>
    /// PostgreSQL timestamptz keeps microseconds; .NET ticks are 100 ns. The lease is
    /// truncated so the stored value equals the in-memory one for the conditional
    /// SaveOutcomeAsync comparison.
    /// </summary>
    public static DateTime TruncateToMicroseconds(DateTime value) =>
        new(value.Ticks - (value.Ticks % 10), value.Kind);

    public void MarkProcessing(DateTime lockedUntil)
    {
        if (Status != WebhookEventStatus.Pending)
        {
            throw new DomainValidationException($"Only pending webhook events can be marked as processing (current status: {Status}).");
        }

        if (lockedUntil <= DateTime.UtcNow)
        {
            throw new DomainValidationException("Lock must be set in the future.");
        }

        Status = WebhookEventStatus.Processing;
        LockedUntil = TruncateToMicroseconds(lockedUntil);
        ClaimedLeaseUntil = LockedUntil;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkProcessed()
    {
        if (Status != WebhookEventStatus.Processing)
        {
            throw new DomainValidationException($"Only processing webhook events can be marked as processed (current status: {Status}).");
        }

        Status = WebhookEventStatus.Processed;
        LockedUntil = null;
        LastError = null;
        ProcessedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkFailed(string error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            throw new DomainValidationException("An error message is required to mark a webhook event as failed.");
        }

        if (Status is WebhookEventStatus.Processed or WebhookEventStatus.Failed)
        {
            throw new DomainValidationException($"Webhook events in status {Status} cannot be marked as failed.");
        }

        Status = WebhookEventStatus.Failed;
        NextRetryAt = null;
        LockedUntil = null;
        LastError = error;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ScheduleRetry(int retryCount, DateTime nextRetryAt, string error)
    {
        if (Status != WebhookEventStatus.Processing)
        {
            throw new DomainValidationException($"Only processing webhook events can be scheduled for retry (current status: {Status}).");
        }

        if (retryCount <= 0)
        {
            throw new DomainValidationException("Retry count must be greater than zero.");
        }

        if (nextRetryAt <= DateTime.UtcNow)
        {
            throw new DomainValidationException("Next retry must be scheduled in the future.");
        }

        Status = WebhookEventStatus.Pending;
        RetryCount = retryCount;
        NextRetryAt = nextRetryAt;
        LockedUntil = null;
        LastError = error;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Requeue()
    {
        if (Status != WebhookEventStatus.Failed)
        {
            throw new DomainValidationException($"Only failed webhook events can be requeued (current status: {Status}).");
        }

        Status = WebhookEventStatus.Pending;
        RetryCount = 0;
        NextRetryAt = null;
        LockedUntil = null;
        // LastError is kept (#730) so the failure evidence survives a requeue;
        // it is overwritten by the next failure or cleared when processing succeeds.
        UpdatedAt = DateTime.UtcNow;
    }
}
