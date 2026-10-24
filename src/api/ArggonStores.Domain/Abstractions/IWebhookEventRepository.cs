using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IWebhookEventRepository
{
    Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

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
