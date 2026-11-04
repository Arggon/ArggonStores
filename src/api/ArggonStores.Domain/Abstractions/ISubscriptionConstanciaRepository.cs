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

    /// <summary>
    /// Platform sweep: pending constancias past <paramref name="nowUtc"/> that have not yet
    /// received a <c>constancia-overdue-72h</c> subscription event. Keyset by Id.
    /// </summary>
    Task<IReadOnlyList<SubscriptionConstancia>> ListOverduePendingAsync(
        DateTime nowUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);
}
