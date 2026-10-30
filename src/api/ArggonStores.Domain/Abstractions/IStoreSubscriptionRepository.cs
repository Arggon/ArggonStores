using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreSubscriptionRepository
{
    Task AddAsync(StoreSubscription subscription, CancellationToken cancellationToken = default);
    Task AddEventAsync(StoreSubscriptionEvent subscriptionEvent, CancellationToken cancellationToken = default);
    Task<StoreSubscription?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>Tracked load for gap-job mutations. Call under <c>RunAs(storeId)</c>.</summary>
    Task<StoreSubscription?> GetTrackedByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Platform sweep: StoreIds that may need a lifecycle tick. Must run under
    /// <c>RunAsPlatform</c> so ADR-0008 (#1038) <c>IsPlatform</c> bypasses the tenant
    /// filter (do not use <c>IgnoreQueryFilters</c>).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListStoreIdsForLifecycleSweepAsync(
        DateTime nowUtc,
        int reminderHorizonDays,
        CancellationToken cancellationToken = default);

    Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        CancellationToken cancellationToken = default);
}
