using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionConstanciaDeliveryRepository
{
    Task AddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default);





    Task<bool> TryAddAsync(SubscriptionConstanciaDelivery delivery, CancellationToken cancellationToken = default);


    Task<SubscriptionConstanciaDelivery?> FindLatestAsync(
        Guid constanciaId,
        Guid storeId,
        string messageType,
        CancellationToken cancellationToken = default);


    Task<bool> HasDeliveredAsync(
        Guid constanciaId,
        Guid storeId,
        string messageType,
        CancellationToken cancellationToken = default);






    Task<string> GetDerivedDeliveryStatusAsync(
        Guid constanciaId,
        Guid storeId,
        CancellationToken cancellationToken = default,
        string messageType = SubscriptionConstanciaDelivery.MessageTypeConstancia);
}
