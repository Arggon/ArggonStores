using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Application.Billing;

/// <summary>Trial create (no card). Used by registration when Billing:SubscriptionsEnabled.</summary>
public static class StoreSubscriptionFactory
{
    public static (StoreSubscription Subscription, StoreSubscriptionEvent StartedEvent) CreateTrialWithEvent(
        Guid storeId,
        DateTime nowUtc,
        Guid b0PlanId)
    {
        var sub = StoreSubscription.CreateTrial(storeId, nowUtc, b0PlanId);
        var evt = StoreSubscriptionEvent.Create(
            storeId,
            sub.Id,
            fromStatus: null,
            toStatus: sub.Status,
            reason: StoreSubscriptionEvent.Reasons.TrialStarted,
            utcNow: nowUtc);
        return (sub, evt);
    }

    public static Guid RequireB0PlanId(SubscriptionPlan? b0)
    {
        if (b0 is null || !string.Equals(b0.Code, "B0", StringComparison.Ordinal))
            throw new DomainValidationException("Published plan B0 is required to start a trial.");
        return b0.Id;
    }
}
