using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing;

public class StoreAccessEvaluatorTests
{
    private static StoreAccessEvaluator Create(int graceDays = 7, int pastDueReadOnlyFromDay = 15) =>
        new(Options.Create(new BillingOptions
        {
            SubscriptionsEnabled = true,
            GraceDays = graceDays,
            SuspendDays = 14,
            RetentionDaysAfterSuspend = 90,
            PastDueGraceDays = 10,
            PastDueReadOnlyFromDay = pastDueReadOnlyFromDay,
            PastDueSuspendFromDay = 30,
            PastDueRetentionDays = 90,
        }));

    private static DateTime Utc(int y, int m, int d) => new(y, m, d, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void T_eval_1_EndOfTrialGrace_InsideGrace_FullAccess()
    {
        var graceStart = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.AwaitingPaymentMethod,
            (int)SubscriptionAccessMode.EndOfTrialGrace,
            graceStart,
            graceStart);
        var caps = Create().Evaluate(view, graceStart.AddDays(6));
        Assert.True(caps.CanMutateCatalog);
        Assert.True(caps.CanCreatePosSale);
        Assert.True(caps.CanUseBilling);
    }

    [Fact]
    public void T_eval_2_EndOfTrialGrace_AtOrAfterGraceDays_ReadOnlyCaps()
    {
        var graceStart = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.AwaitingPaymentMethod,
            (int)SubscriptionAccessMode.EndOfTrialGrace,
            graceStart,
            graceStart);
        var caps = Create().Evaluate(view, graceStart.AddDays(7));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanCreatePosSale);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanExport);
        Assert.True(caps.CanBrowseStorefront);
    }

    [Fact]
    public void T_eval_3_BillingOnly_BillingSupportExportOnly()
    {
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.AwaitingPaymentMethod,
            (int)SubscriptionAccessMode.BillingOnly,
            null,
            Utc(2026, 1, 1));
        var caps = Create().Evaluate(view, Utc(2026, 1, 2));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanCreatePosSale);
        Assert.False(caps.CanBrowseStorefront);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanUseSupport);
        Assert.True(caps.CanExport);
    }

    [Fact]
    public void T_eval_4_AccessModeNull_Awaiting_BillingOnlyDeny()
    {
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.AwaitingPaymentMethod,
            null,
            null,
            Utc(2026, 1, 1));
        var caps = Create().Evaluate(view, Utc(2026, 1, 2));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanCreatePosSale);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanExport);
    }

    [Fact]
    public void T_eval_5_AccessModeUnknownCorrupt_BillingOnlyDeny()
    {
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.AwaitingPaymentMethod,
            accessModeRaw: 99,
            graceStartedAt: null,
            trialEndsAt: Utc(2026, 1, 1));
        var caps = Create().Evaluate(view, Utc(2026, 1, 2));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanStaffCashierLogin);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanExport);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Suspended)]
    [InlineData(SubscriptionStatus.Cancelled)]
    public void T_eval_6_SuspendedOrCancelled_ExportYesMutateNo(SubscriptionStatus status)
    {
        var view = StoreSubscriptionView.FromRaw(status, null, null, Utc(2026, 1, 1));
        var caps = Create().Evaluate(view, Utc(2026, 2, 1));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanCreatePosSale);
        Assert.True(caps.CanExport);
        Assert.True(caps.CanUseBilling);
    }

    [Fact]
    public void Trial_And_Active_AreFull()
    {
        var eval = Create();
        Assert.True(eval.Evaluate(
            StoreSubscriptionView.FromRaw(SubscriptionStatus.Trial, null, null, Utc(2026, 4, 1)),
            Utc(2026, 1, 1)).CanMutateCatalog);
        Assert.True(eval.Evaluate(
            StoreSubscriptionView.FromRaw(SubscriptionStatus.Active, null, null, Utc(2026, 1, 1)),
            Utc(2026, 1, 1)).CanMutateCatalog);
    }

    [Fact]
    public void T_eval_7_PastDue_NullGraceStartedAt_FailClosedReadOnly()
    {
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.PastDue,
            null,
            graceStartedAt: null,
            trialEndsAt: Utc(2026, 1, 1));
        var caps = Create().Evaluate(view, Utc(2026, 1, 2));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanCreatePosSale);
        Assert.True(caps.CanBrowseStorefront);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanExport);
    }

    [Fact]
    public void T_eval_8_PastDue_InsideReadOnlyFromDay_Full()
    {
        // Option B (#1032): full until day 15; day 10 is soft messaging only.
        var start = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.PastDue,
            null,
            graceStartedAt: start,
            trialEndsAt: start);
        var caps = Create().Evaluate(view, start.AddDays(14));
        Assert.True(caps.CanMutateCatalog);
        Assert.True(Create().Evaluate(view, start.AddDays(10)).CanMutateCatalog);
    }

    [Fact]
    public void T_eval_9_PastDue_AtOrAfterReadOnlyFromDay_ReadOnlyCaps()
    {
        var start = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.PastDue,
            null,
            graceStartedAt: start,
            trialEndsAt: start);
        var caps = Create().Evaluate(view, start.AddDays(15));
        Assert.False(caps.CanMutateCatalog);
        Assert.True(caps.CanBrowseStorefront);
        Assert.True(caps.CanExport);
    }

    [Fact]
    public void T_eval_10_PastDue_AtOrAfterSuspendFromDay_BillingSupportExportOnly()
    {
        // design-972 / PD3: soft-enforce Suspended caps if gap job lags past day 30.
        var start = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.PastDue,
            null,
            graceStartedAt: start,
            trialEndsAt: start,
            graceKindRaw: (int)SubscriptionGraceKind.PastDue);
        var caps = Create().Evaluate(view, start.AddDays(30));
        Assert.False(caps.CanMutateCatalog);
        Assert.False(caps.CanBrowseStorefront);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanExport);
        Assert.True(caps.CanUseSupport);
    }

    [Fact]
    public void T_eval_11_ReadOnly_PastDueClock_PastSuspend_SoftSuspendedCaps()
    {
        var start = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.ReadOnly,
            null,
            graceStartedAt: start,
            trialEndsAt: start,
            graceKindRaw: (int)SubscriptionGraceKind.PastDue);
        var caps = Create().Evaluate(view, start.AddDays(30));
        Assert.False(caps.CanBrowseStorefront);
        Assert.True(caps.CanUseBilling);
        Assert.True(caps.CanExport);
    }

    [Fact]
    public void T_eval_12_ReadOnly_PastDueClock_BeforeSuspend_StillReadOnlyCaps()
    {
        var start = Utc(2026, 1, 1);
        var view = StoreSubscriptionView.FromRaw(
            SubscriptionStatus.ReadOnly,
            null,
            graceStartedAt: start,
            trialEndsAt: start,
            graceKindRaw: (int)SubscriptionGraceKind.PastDue);
        var caps = Create().Evaluate(view, start.AddDays(20));
        Assert.False(caps.CanMutateCatalog);
        Assert.True(caps.CanBrowseStorefront);
        Assert.True(caps.CanUseBilling);
    }
}

