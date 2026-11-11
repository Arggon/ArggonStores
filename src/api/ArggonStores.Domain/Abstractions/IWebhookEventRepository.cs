using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Webhooks;

namespace ArggonStores.Domain.Abstractions;

public interface IWebhookEventRepository
{
    Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// #823 (QA P1): MercadoPago announces refunds, chargebacks, mediation and partial
    /// refunds as new notifications for the SAME payment id, which collide with the stored
    /// event on (Provider, StoreId, ProviderReference). This decides whether the stored event
    /// of the same store is processed again. Hardened in #845:
    /// <list type="bullet">
    /// <item>Deliveries are compared by notification id + action, not raw bytes
    /// (<see cref="WebhookRequeuePolicy.DeliveryKey"/>); a byte-only difference is a Duplicate.</item>
    /// <item>A Processed event is requeued, but not sooner than
    /// <see cref="WebhookRequeueOptions.Cooldown"/> after its last update (NextRetryAt defers it).</item>
    /// <item>A Processing event's lease is never taken over: it is flagged
    /// (<see cref="WebhookEvent.RequeueRequested"/>) and <see cref="SaveOutcomeAsync"/> turns a
    /// Processed outcome back into Pending.</item>
    /// <item>A Pending or already-flagged event coalesces. Past
    /// <see cref="WebhookRequeueOptions.MaxRequeuesPerEvent"/> requeues the event is throttled to
    /// <see cref="WebhookRequeueOptions.CappedInterval"/> (never dropped); the count resets
    /// when processing sees a new MP payment state.</item>
    /// <item>Failed (dead-lettered) events are left for the operator.</item>
    /// </list>
    /// Writes are guarded UPDATEs on the loaded state (optimistic), retried a few times when
    /// a worker changes the row in between.
    /// </summary>
    Task<WebhookRequeueResult> RequeueOnNewDeliveryAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
        int batchSize,
        DateTime now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task SaveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists the outcome (status, error, retry schedule) of <paramref name="webhookEvent"/>
    /// by id with a conditional UPDATE (Security P3, #759): only while the row is still
    /// Processing with the lease this worker claimed
    /// (<see cref="WebhookEvent.ClaimedLeaseUntil"/>). Returns false when the lease was lost
    /// (another worker reclaimed the event) and nothing was written. Safe when the instance
    /// was detached by a ChangeTracker.Clear() in the payment transaction (#746 round 4).
    /// #845: when the row is flagged <see cref="WebhookEvent.RequeueRequested"/> and the outcome
    /// is Processed, the row is written as Pending instead (the flag is always cleared).
    /// </summary>
    Task<bool> SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(Guid storeId, int take, CancellationToken cancellationToken = default);

    Task<WebhookEvent?> GetByIdForStoreAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);

    Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default);

    /// <summary>
    /// Insert a platform subscription inbox row with <c>StoreId</c> NULL under the partial unique
    /// (<c>Provider</c>, <c>ProviderReference</c>) WHERE StoreId IS NULL. Uses
    /// INSERT … ON CONFLICT DO NOTHING so a 23505 never aborts the ambient transaction.
    /// Returns true when a row was inserted; false on duplicate (skip side effects, return 2xx).
    /// </summary>
    Task<bool> TryInsertPlatformSubscriptionInboxAsync(
        string providerReference,
        string rawPayload,
        DateTime createdAtUtc,
        CancellationToken cancellationToken = default);
}
