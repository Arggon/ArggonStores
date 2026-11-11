using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Delivery port for art. 10 ter constancia / B1 acuse (#745 / #1005b).
/// </summary>
public interface IConstanciaDelivery
{
    Task DeliverAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default);
}

/// <summary>No-op delivery; channel stays <see cref="SubscriptionConstancia.ChannelPending"/>.</summary>
public sealed class NoOpConstanciaDelivery : IConstanciaDelivery
{
    public Task DeliverAsync(SubscriptionConstancia constancia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(constancia);
        return Task.CompletedTask;
    }
}
