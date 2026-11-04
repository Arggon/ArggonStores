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
    /// <para>
    /// <b>Delivery PR must also exclude delivered constancias</b> (L2 / #745 B2). Today
    /// <see cref="SubscriptionConstancia.DeliveryStatus"/> is fixed at Pending with no UPDATE
    /// path, so the sweep keys on a value that never flips. When delivery is wired (append-only
    /// delivered event or expanded status), <c>ListOverduePendingAsync</c> must stop returning
    /// rows that were successfully delivered — otherwise every historical constancia looks overdue.
    /// </para>
    /// </summary>
    Task<IReadOnlyList<SubscriptionConstancia>> ListOverduePendingAsync(
        DateTime nowUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);
}
