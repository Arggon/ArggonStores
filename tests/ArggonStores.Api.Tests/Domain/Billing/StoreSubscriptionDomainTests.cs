using System.Reflection;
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
    public void T_sub_1b_CreateTrial_RejectsNonUtcKind()
    {
        var local = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Local);
        Assert.Throws<DomainValidationException>(() =>
            StoreSubscription.CreateTrial(StoreId, local, SubscriptionPlan.SeedIds.B0));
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

    [Theory]
    [InlineData(SubscriptionStatus.Suspended)]
    [InlineData(SubscriptionStatus.Cancelled)]
    public void T_sub_3_EnterBillingOnly_FromSuspendedOrCancelled_AccessBillingOnly(SubscriptionStatus from)
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        SetStatus(sub, from);
        sub.EnterAwaitingPaymentMethodBillingOnly(Now.AddDays(1));
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.BillingOnly, sub.AccessMode);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Trial)]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.ReadOnly)]
    public void T_sub_3b_EnterBillingOnly_FromDisallowedStatus_Throws(SubscriptionStatus from)
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        SetStatus(sub, from);
        Assert.Throws<DomainValidationException>(() =>
            sub.EnterAwaitingPaymentMethodBillingOnly(Now.AddDays(1)));
    }

    [Fact]
    public void T_sub_4_LeaveAwaitingToActive_ClearsAccessMode_AfterStatusLeavesAwaiting()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        Assert.NotNull(sub.AccessMode);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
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

    /// <summary>Slice 1 has no Suspended/Cancelled transitions yet; set Status for ADR allowlist tests.</summary>
    private static void SetStatus(StoreSubscription sub, SubscriptionStatus status)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Status))
            ?? throw new InvalidOperationException("Status property missing.");
        prop.SetValue(sub, status);
    }
}
