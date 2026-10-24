using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IWebhookEventRepository
{
    Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// #823 (QA P1): MercadoPago announces refunds, chargebacks, mediation and partial
    /// refunds as new notifications for the SAME payment id, which collide with the stored
    /// event on (Provider, StoreId, ProviderReference). When the stored event is Processed
    /// or Processing and its raw payload differs from <paramref name="webhookEvent"/>'s (a new
    /// notification: MP gives every delivery its own notification id), it is moved back to
    /// Pending with the new payload so the processor re-fetches the payment truth. An
    /// identical payload is a true replay and stays deduped. Failed (dead-lettered) events are
    /// left for the operator and need a manual requeue. Returns true when the stored event
    /// was requeued.
    /// <para>
    /// Requeuing a Processing event intentionally discards the in-flight worker's outcome:
    /// its lease is cleared, so its conditional <c>SaveOutcomeAsync</c> matches no row and is
    /// only logged as a lost lease. The event is re-claimed and re-reads the MP payment
    /// truth; the order transitions behind it are idempotent under the order row lock.
    /// </para>
    /// </summary>
    Task<bool> RequeueOnNewDeliveryAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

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
    /// </summary>
    Task<bool> SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(Guid storeId, int take, CancellationToken cancellationToken = default);

    Task<WebhookEvent?> GetByIdForStoreAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);

    Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default);
}
