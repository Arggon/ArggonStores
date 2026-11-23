using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreSubscriptionRepository
{
    Task AddAsync(StoreSubscription subscription, CancellationToken cancellationToken = default);
    Task AddEventAsync(StoreSubscriptionEvent subscriptionEvent, CancellationToken cancellationToken = default);
    Task<StoreSubscription?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);


    Task<StoreSubscription?> GetTrackedByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);






    Task<StoreSubscription?> GetTrackedByStoreIdForUpdateAsync(Guid storeId, CancellationToken cancellationToken = default);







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





    Task<bool> HasEventWithReasonAsync(
        Guid storeSubscriptionId,
        string reason,
        string? providerReference,
        CancellationToken cancellationToken = default);





    Task<Guid?> FindStoreIdByMpPreapprovalIdAsync(string mpPreapprovalId, CancellationToken cancellationToken = default);





    Task<IReadOnlyList<Guid>> ListStoreIdsForBandSweepAsync(
        Guid? afterStoreId,
        int take,
        CancellationToken cancellationToken = default);
}

