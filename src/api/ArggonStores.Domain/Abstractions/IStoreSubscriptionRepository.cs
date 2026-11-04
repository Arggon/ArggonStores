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
    /// Tracked load with <c>SELECT … FOR UPDATE</c>. Must run inside an open transaction
    /// (<see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/>) so the row lock serializes
    /// concurrent preapproval starts (#973 S3a Security P2-3).
    /// </summary>
    Task<StoreSubscription?> GetTrackedByStoreIdForUpdateAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Platform sweep page: StoreIds that may need a lifecycle tick, ordered by StoreId
    /// (keyset: rows with StoreId &gt; <paramref name="afterStoreId"/>). Must run under
    /// <c>RunAsPlatform</c> so ADR-0008 (#1038) <c>IsPlatform</c> bypasses the tenant
    /// filter (do not use <c>IgnoreQueryFilters</c>).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListStoreIdsForLifecycleSweepAsync(
        DateTime nowUtc,
        int reminderHorizonDays,
        Guid? afterStoreId,
        int take,
        CancellationToken cancellationToken = default);

    Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="HasEventWithReasonAsync(Guid, string, CancellationToken)"/> but also
    /// matches <paramref name="providerReference"/> (e.g. tramiteId for constancia overdue).
    /// </summary>
    Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        string? providerReference,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Platform lookup by linked MpPreapprovalId. Call under <c>RunAsPlatform</c> only
    /// to resolve the store; all subsequent writes use <c>RunAs(storeId)</c> (ADR-0008).
    /// </summary>
    Task<Guid?> FindStoreIdByMpPreapprovalIdAsync(string mpPreapprovalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Platform sweep page for the daily band job (#973 Slice 5). Excludes Cancelled.
    /// Call under <c>RunAsPlatform</c>. Keyset OrderBy(StoreId).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListStoreIdsForBandSweepAsync(
        Guid? afterStoreId,
        int take,
        CancellationToken cancellationToken = default);
}

