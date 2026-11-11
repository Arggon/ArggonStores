using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionCancellationRequestRepository
{
    Task AddAsync(SubscriptionCancellationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Latest request for this store + kind (idempotent replay). Call under <c>RunAs(storeId)</c>.
    /// </summary>
    Task<SubscriptionCancellationRequest?> FindLatestByStoreAndKindAsync(
        Guid storeId,
        string kind,
        CancellationToken cancellationToken = default);
}
