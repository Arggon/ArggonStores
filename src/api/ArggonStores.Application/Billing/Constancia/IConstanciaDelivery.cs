using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Delivery port for art. 10 ter constancia (#745 B2). Real channel waits on Gonzalo's #1005
/// decision and counsel confirmation of form (email-to-account is the SaaS candidate).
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
