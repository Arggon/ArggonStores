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
}
