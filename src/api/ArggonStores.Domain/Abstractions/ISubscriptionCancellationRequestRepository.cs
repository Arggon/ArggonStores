using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionCancellationRequestRepository
{
    Task AddAsync(SubscriptionCancellationRequest request, CancellationToken cancellationToken = default);




    Task<SubscriptionCancellationRequest?> FindLatestByStoreAndKindAsync(
        Guid storeId,
        string kind,
        CancellationToken cancellationToken = default);
}
