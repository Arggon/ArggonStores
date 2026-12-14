using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Billing;

public class BandEvaluationDomainTests
{
    [Fact]
    public void NoticeHigherBand_LocksPending_RejectsDifferentPending()
    {
        var now = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var sub = StoreSubscription.CreateTrial(Guid.NewGuid(), now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        var activatedAt = sub.TrialEndsAt.AddDays(1);
        sub.ActivateFromAwaitingWithPeriod(activatedAt, activatedAt, activatedAt.AddMonths(1));

        var first = sub.NoticeHigherBand(
            SubscriptionPlan.SeedIds.B1, now, now.AddDays(15));
        Assert.NotNull(first);
        Assert.Equal(SubscriptionPlan.SeedIds.B1, sub.PendingPlanId);

        Assert.Throws<DomainValidationException>(() =>
            sub.NoticeHigherBand(SubscriptionPlan.SeedIds.B2, now.AddDays(1), now.AddDays(16)));
        Assert.Equal(SubscriptionPlan.SeedIds.B1, sub.PendingPlanId);
    }

    [Fact]
    public void ApplyPendingBandPlan_BeforeEffective_Throws()
    {
        var now = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var sub = StoreSubscription.CreateTrial(Guid.NewGuid(), now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        var activatedAt = sub.TrialEndsAt.AddDays(1);
        sub.ActivateFromAwaitingWithPeriod(activatedAt, activatedAt, activatedAt.AddMonths(1));
        sub.NoticeHigherBand(SubscriptionPlan.SeedIds.B1, now, now.AddDays(15));

        Assert.Throws<DomainValidationException>(() =>
            sub.ApplyPendingBandPlan(SubscriptionPlan.SeedIds.B1, now.AddDays(14)));
    }
}
