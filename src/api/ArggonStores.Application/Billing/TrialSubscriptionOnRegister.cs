using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

public sealed class TrialSubscriptionOnRegister : ITrialSubscriptionOnRegister
{
    private readonly BillingOptions _options;
    private readonly ISubscriptionPlanRepository _plans;
    private readonly IStoreSubscriptionRepository _subscriptions;

    public TrialSubscriptionOnRegister(
        IOptions<BillingOptions> options,
        ISubscriptionPlanRepository plans,
        IStoreSubscriptionRepository subscriptions)
    {
        _options = options.Value;
        _plans = plans;
        _subscriptions = subscriptions;
    }

    public async Task EnsureTrialAsync(Guid storeId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        if (!_options.SubscriptionsEnabled)
            return;

        var existing = await _subscriptions.GetByStoreIdAsync(storeId, cancellationToken);
        if (existing is not null)
            return;

        var b0 = await _plans.GetByCodeAsync("B0", cancellationToken);
        var b0Id = StoreSubscriptionFactory.RequireB0PlanId(b0);
        var (sub, evt) = StoreSubscriptionFactory.CreateTrialWithEvent(storeId, utcNow, b0Id);
        await _subscriptions.AddAsync(sub, cancellationToken);
        await _subscriptions.AddEventAsync(evt, cancellationToken);
    }
}
