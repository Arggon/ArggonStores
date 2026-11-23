using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Constancia;




public interface IConstanciaDelivery
{
    Task DeliverAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default);
}


public sealed class NoOpConstanciaDelivery : IConstanciaDelivery
{
    public Task DeliverAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        return Task.CompletedTask;
    }
}
