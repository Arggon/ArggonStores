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
        var evt = sub.EnterAwaitingPaymentMethodEndOfTrial(later);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.EndOfTrialGrace, sub.AccessMode);
        Assert.Equal(sub.TrialEndsAt, sub.GraceStartedAt);
        Assert.Equal(SubscriptionGraceKind.EndOfTrial, sub.GraceKind);
        Assert.NotEqual(later, sub.GraceStartedAt);
        Assert.Equal(StoreSubscriptionEvent.Reasons.TrialEndedAwaiting, evt.Reason);
        Assert.Equal(SubscriptionStatus.Trial, evt.FromStatus);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, evt.ToStatus);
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

    [Fact]
    public void T_sub_5_EnterReadOnly_FromEndOfTrialGrace_ClearsAccessMode_SetsReadOnlySince()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        var at = Now.AddMonths(3).AddDays(7);
        var evt = sub.EnterReadOnly(at);
        Assert.Equal(SubscriptionStatus.ReadOnly, sub.Status);
        Assert.Null(sub.AccessMode);
        Assert.Equal(at, sub.ReadOnlySince);
        Assert.Equal(StoreSubscriptionEvent.Reasons.EnteredReadOnly, evt.Reason);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, evt.FromStatus);
    }

    [Fact]
    public void T_sub_5b_EnterReadOnly_FromBillingOnly_Throws()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        SetStatus(sub, SubscriptionStatus.Suspended);
        sub.EnterAwaitingPaymentMethodBillingOnly(Now.AddDays(1));
        Assert.Throws<DomainValidationException>(() => sub.EnterReadOnly(Now.AddDays(2)));
    }

    [Fact]
    public void T_sub_5c_EnterReadOnly_FromPastDue_Ok()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        SetStatus(sub, SubscriptionStatus.Active);
        sub.EnterPastDue(Now, Now);
        Assert.Equal(SubscriptionGraceKind.PastDue, sub.GraceKind);
        var at = Now.AddDays(15);
        var evt = sub.EnterReadOnly(at);
        Assert.Equal(SubscriptionStatus.ReadOnly, sub.Status);
        Assert.Equal(SubscriptionGraceKind.PastDue, sub.GraceKind); // kept through ReadOnly
        Assert.Equal(SubscriptionStatus.PastDue, evt.FromStatus);
    }

    [Fact]
    public void T_sub_5d_EnterPastDue_SetsGraceKind_KeptThroughSuspend()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        SetStatus(sub, SubscriptionStatus.Active);
        sub.EnterPastDue(Now, Now);
        sub.EnterReadOnly(Now.AddDays(15));
        sub.EnterSuspended(Now.AddDays(30));
        Assert.Equal(SubscriptionGraceKind.PastDue, sub.GraceKind);
        sub.StartRetention(Now.AddDays(120));
        Assert.Equal(SubscriptionGraceKind.PastDue, sub.GraceKind); // kept through retention
    }

    [Fact]
    public void T_sub_2b_GraceKind_ClearedOnActive()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        Assert.Equal(SubscriptionGraceKind.EndOfTrial, sub.GraceKind);
        sub.TransitionToActiveClearingAccessMode(Now.AddMonths(3).AddDays(1));
        Assert.Null(sub.GraceKind);
    }

    [Fact]
    public void T_sub_6_EnterSuspended_FromReadOnly_SetsSuspendedSince()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        sub.EnterReadOnly(Now.AddMonths(3).AddDays(7));
        var at = Now.AddMonths(3).AddDays(14);
        var evt = sub.EnterSuspended(at);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Equal(at, sub.SuspendedSince);
        Assert.Equal(SubscriptionGraceKind.EndOfTrial, sub.GraceKind);
        Assert.Equal(StoreSubscriptionEvent.Reasons.EnteredSuspended, evt.Reason);
    }

    [Fact]
    public void T_sub_7_StartRetention_FromSuspended_CancelsWithRetentionElapsed()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        sub.EnterReadOnly(Now.AddMonths(3).AddDays(7));
        sub.EnterSuspended(Now.AddMonths(3).AddDays(14));
        var at = Now.AddMonths(3).AddDays(90);
        var evt = sub.StartRetention(at);
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(SubscriptionCancelReasons.RetentionElapsed, sub.CancelReason);
        Assert.Equal(at, sub.CancelledAt);
        Assert.Equal(StoreSubscriptionEvent.Reasons.RetentionStarted, evt.Reason);
    }

    [Fact]
    public void T_sub_7b_StartRetention_DoesNotFlipIsActive_Contract()
    {
        // Domain has no Store.IsActive reference; retention only mutates subscription fields.
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.EnterAwaitingPaymentMethodEndOfTrial(Now.AddMonths(3));
        sub.EnterReadOnly(Now.AddMonths(3).AddDays(7));
        sub.EnterSuspended(Now.AddMonths(3).AddDays(14));
        sub.StartRetention(Now.AddMonths(3).AddDays(90));
        Assert.Null(typeof(StoreSubscription).GetProperty("IsActive"));
    }


    [Fact]
    public void CancelByBaja_FromActive_SetsCancelledAndMerchantBajaEvent()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(Now.AddDays(1), Now.AddDays(1), Now.AddDays(1).AddMonths(1));
        var at = Now.AddDays(2);
        var evt = sub.CancelByBaja(at);
        Assert.NotNull(evt);
        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(SubscriptionCancelReasons.Baja, sub.CancelReason);
        Assert.Equal(at, sub.CancelledAt);
        Assert.Equal(StoreSubscriptionEvent.Reasons.MerchantBaja, evt!.Reason);
    }

    [Fact]
    public void CancelByBaja_WhenAlreadyBaja_IsIdempotentNullEvent()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(Now.AddDays(1), Now.AddDays(1), Now.AddDays(1).AddMonths(1));
        sub.CancelByBaja(Now.AddDays(2));
        Assert.Null(sub.CancelByBaja(Now.AddDays(3)));
        Assert.Equal(SubscriptionCancelReasons.Baja, sub.CancelReason);
    }

    [Fact]
    public void CancelByBaja_WhenCancelledOtherReason_Throws()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.CancelFromMercadoPago(Now.AddDays(1));
        Assert.Throws<DomainValidationException>(() => sub.CancelByBaja(Now.AddDays(2)));
    }

    [Fact]
    public void CancelByArrepentimiento_FromActive_SetsReason()
    {
        var sub = StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(Now.AddDays(1), Now.AddDays(1), Now.AddDays(1).AddMonths(1));
        var evt = sub.CancelByArrepentimiento(Now.AddDays(2));
        Assert.NotNull(evt);
        Assert.Equal(SubscriptionCancelReasons.Arrepentimiento, sub.CancelReason);
        Assert.Equal(StoreSubscriptionEvent.Reasons.MerchantArrepentimiento, evt!.Reason);
    }

    private static void SetStatus(StoreSubscription sub, SubscriptionStatus status) =>
        SetProp(sub, nameof(StoreSubscription.Status), status);

    private static void SetProp(object target, string name, object? value)
    {
        var prop = typeof(StoreSubscription).GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }
}
