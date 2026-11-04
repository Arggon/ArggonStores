using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionConstanciaDeliveryRepository
{
    Task AddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>
    /// Insert delivery row. Returns <c>false</c> when a unique violation (SQLSTATE 23505)
    /// indicates a concurrent Delivered insert already won — Architect H2.
    /// </summary>
    Task<bool> TryAddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>Latest delivery row for a constancia + message type, if any.</summary>
    Task<SubscriptionConstanciaDelivery?> FindLatestAsync(
        Guid constanciaId,
        Guid storeId,
        string messageType,
        CancellationToken cancellationToken = default);

    /// <summary>True when a Delivered outcome exists for the given message type (sweep exclusion).</summary>
    Task<bool> HasDeliveredAsync(
        Guid constanciaId,
        Guid storeId,
        string messageType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Current delivery status derived from append-only delivery rows for
    /// <paramref name="messageType"/> (default Constancia / art. 10 ter):
    /// latest outcome, or <see cref="SubscriptionConstancia.DeliveryStatusPending"/> when none.
    /// </summary>
    Task<string> GetDerivedDeliveryStatusAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default,
        string messageType = SubscriptionConstanciaDelivery.MessageTypeConstancia);
}
