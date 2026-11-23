using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionConstanciaRepository
{
    Task AddAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default);

    Task<SubscriptionConstancia?> FindByCancellationRequestIdAsync(
        Guid cancellationRequestId,
        CancellationToken cancellationToken = default);

    Task<SubscriptionConstancia?> FindByTramiteIdAsync(
        string tramiteId,
        CancellationToken cancellationToken = default);


    Task<IReadOnlyList<SubscriptionConstancia>> ListByStoreIdAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);


    Task<SubscriptionConstancia?> FindByIdForStoreAsync(
        Guid id,
        Guid storeId,
        CancellationToken cancellationToken = default);





    Task<IReadOnlyList<SubscriptionConstancia>> ListOverduePendingAsync(
        DateTime nowUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);


    Task<SubscriptionConstancia?> FindLatestArrepentimientoForSubscriptionAsync(
        Guid storeSubscriptionId,
        CancellationToken cancellationToken = default);


    Task<int> GetMaxVersionForCancellationRequestAsync(
        Guid cancellationRequestId,
        CancellationToken cancellationToken = default);
}
