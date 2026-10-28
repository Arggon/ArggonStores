using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IStoreSubscriptionRepository
{
    Task AddAsync(StoreSubscription subscription, CancellationToken cancellationToken = default);
    Task AddEventAsync(StoreSubscriptionEvent subscriptionEvent, CancellationToken cancellationToken = default);
    Task<StoreSubscription?> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default);
}
