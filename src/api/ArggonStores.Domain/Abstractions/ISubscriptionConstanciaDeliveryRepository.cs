using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionConstanciaDeliveryRepository
{
    Task AddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>Latest delivery row for a constancia, if any.</summary>
    Task<SubscriptionConstanciaDelivery?> FindLatestAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>True when a Delivered outcome exists (sweep exclusion).</summary>
    Task<bool> HasDeliveredAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Current delivery status derived from append-only delivery rows:
    /// latest <see cref="SubscriptionConstanciaDelivery.Outcome"/>, or
    /// <see cref="SubscriptionConstancia.DeliveryStatusPending"/> when there are no rows.
    /// This is the only status readers / DTOs / exports / sweeps should use —
    /// not <see cref="SubscriptionConstancia.DeliveryStatus"/> (create-time only).
    /// </summary>
    Task<string> GetDerivedDeliveryStatusAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default);
}
