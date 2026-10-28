using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain.Billing;

public class StoreSubscriptionDomainTests
{
    private static readonly Guid StoreId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly DateTime Now = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void T_sub_1_CreateTrial_StatusTrial_AccessNull_B0_ExternalRef_Plus3Months()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        Assert.Equal(SubscriptionStatus.Trial, sub.Status);
        Assert.Null(sub.AccessMode);
        Assert.Equal(SubscriptionPlan.SeedIds.B0, sub.PlanId);
        Assert.Equal($"store:{StoreId}", sub.ExternalReference);
        Assert.Equal(Now, sub.TrialStartedAt);
        Assert.Equal(Now.AddMonths(3), sub.TrialEndsAt);
    }

    [Fact]
    public void T_sub_2_EnterEndOfTrial_AccessEndOfTrialGrace_GraceStartedAtEqualsTrialEndsAt()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        var later = Now.AddMonths(3).AddHours(1);
        sub.EnterAwaitingPaymentMethodEndOfTrial(later);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.EndOfTrialGrace, sub.AccessMode);
        Assert.Equal(sub.TrialEndsAt, sub.GraceStartedAt);
        Assert.NotEqual(later, sub.GraceStartedAt);
    }

    [Fact]
    public void T_sub_3_EnterBillingOnly_AccessBillingOnly()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodBillingOnly(Now.AddDays(1));
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.BillingOnly, sub.AccessMode);
    }

    [Fact]
    public void T_sub_4_LeaveAwaitingToActive_ClearsAccessMode()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        Assert.NotNull(sub.AccessMode);
        sub.TransitionToActiveClearingAccessMode(Now.AddMonths(3).AddDays(1));
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.AccessMode);
    }

    [Fact]
    public void SetAccessMode_WhenNotAwaiting_Throws()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        Assert.Throws<DomainValidationException>(() =>
            sub.SetAccessMode(SubscriptionAccessMode.BillingOnly));
    }
}
