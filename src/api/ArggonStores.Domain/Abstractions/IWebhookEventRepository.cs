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
    /// by id. Safe when the instance was detached by a ChangeTracker.Clear() in the
    /// payment transaction (#746 round 4): the row is reloaded and the values copied.
    /// </summary>
    Task SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(int take, CancellationToken cancellationToken = default);

    Task<WebhookEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default);
}
