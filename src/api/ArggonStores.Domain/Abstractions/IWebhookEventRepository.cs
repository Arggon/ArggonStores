using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Webhooks;

namespace ArggonStores.Domain.Abstractions;

public interface IWebhookEventRepository
{
    Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);























    Task<WebhookRequeueResult> RequeueOnNewDeliveryAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
        int batchSize,
        DateTime now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task SaveAsync(CancellationToken cancellationToken = default);











    Task<bool> SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(Guid storeId, int take, CancellationToken cancellationToken = default);

    Task<WebhookEvent?> GetByIdForStoreAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default);

    Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default);







    Task<bool> TryInsertPlatformSubscriptionInboxAsync(
        string providerReference,
        string rawPayload,
        DateTime createdAtUtc,
        CancellationToken cancellationToken = default);
}
