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

    /// <summary>Store-scoped list for Mi suscripción (#1207). Newest first.</summary>
    Task<IReadOnlyList<SubscriptionConstancia>> ListByStoreIdAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>Store-scoped get by id (defense in depth with tenant filter).</summary>
    Task<SubscriptionConstancia?> FindByIdForStoreAsync(
        Guid id,
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Overdue constancias with no Delivered delivery row yet (Pending create-time status;
    /// Unknown deliveries still count as pending for the 72h sweep).
    /// </summary>
    Task<IReadOnlyList<SubscriptionConstancia>> ListOverduePendingAsync(
        DateTime nowUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>#1210: latest (highest Version) arrepentimiento constancia for a subscription.</summary>
    Task<SubscriptionConstancia?> FindLatestArrepentimientoForSubscriptionAsync(
        Guid storeSubscriptionId,
        CancellationToken cancellationToken = default);

    /// <summary>#1210: highest Version for a cancellation request (0 if none).</summary>
    Task<int> GetMaxVersionForCancellationRequestAsync(
        Guid cancellationRequestId,
        CancellationToken cancellationToken = default);
}
