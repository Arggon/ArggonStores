using System.Reflection;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Sandbox;

public static class BillingSandboxFixtures
{
    public static readonly Guid DefaultStoreId = Guid.Parse("976b0001-0000-4000-8000-000000000001");

    public static StoreSubscription Trial(
        DateTime trialStartedAtUtc,
        Guid? storeId = null,
        Guid? planId = null) =>
        StoreSubscription.CreateTrial(
            storeId ?? DefaultStoreId,
            EnsureUtc(trialStartedAtUtc),
            planId ?? SubscriptionPlan.SeedIds.B0);

    public static StoreSubscription EndOfTrialAwaiting(DateTime trialStartedAtUtc, Guid? storeId = null)
    {
        var sub = Trial(trialStartedAtUtc, storeId);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        return sub;
    }

    public static StoreSubscription ActivePaidWithPreapproval(
        DateTime trialStartedAtUtc,
        string preapprovalId,
        DateTime? periodStartUtc = null,
        Guid? storeId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preapprovalId);
        var sub = Trial(trialStartedAtUtc, storeId);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        var activatedAt = EnsureUtc(sub.TrialEndsAt.AddDays(1));
        var periodStart = EnsureUtc(periodStartUtc ?? activatedAt);
        sub.ActivateFromAwaitingWithPeriod(activatedAt, periodStart, periodStart.AddMonths(1));
        sub.LinkMpPreapproval(preapprovalId, activatedAt);
        return sub;
    }

    public static StoreSubscription ActiveWithPreapproval(
        DateTime trialStartedAtUtc,
        string preapprovalId,
        Guid? storeId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preapprovalId);
        var sub = Trial(trialStartedAtUtc, storeId);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        var activatedAt = sub.TrialEndsAt.AddDays(1);
        sub.ActivateFromAwaitingWithPeriod(activatedAt, activatedAt, activatedAt.AddMonths(1));
        SetProp(sub, nameof(StoreSubscription.MpPreapprovalId), preapprovalId);
        return sub;
    }

    public static StoreSubscription PastDueFromDecline(
        DateTime trialStartedAtUtc,
        DateTime graceStartedAtUtc,
        string preapprovalId,
        Guid? storeId = null)
    {
        var sub = ActiveWithPreapproval(trialStartedAtUtc, preapprovalId, storeId);
        sub.EnterPastDue(EnsureUtc(graceStartedAtUtc), EnsureUtc(graceStartedAtUtc));
        return sub;
    }

    public static BillingOptions ApprovedClocks() => new()
    {
        SubscriptionsEnabled = true,
        GraceDays = 7,
        SuspendDays = 14,
        RetentionDaysAfterSuspend = 90,
        TrialReminderDaysBeforeEnd = [14, 7, 1],
        PastDueGraceDays = 10,
        PastDueReadOnlyFromDay = 15,
        PastDueSuspendFromDay = 30,
        PastDueRetentionDays = 90,
        BandUpgradeNoticeDays = 15,
        BandDowngradeCycles = 2,
        GmvWindowDays = 90,
    };

    public static IReadOnlyList<StoreSubscriptionEvent> DriveGapClocks(
        StoreSubscription sub,
        DateTime nowUtc,
        BillingOptions? options = null)
    {
        options ??= ApprovedClocks();
        EnsureUtc(nowUtc);
        var events = new List<StoreSubscriptionEvent>();

        if (sub.Status == SubscriptionStatus.AwaitingPaymentMethod
            && sub.AccessMode == SubscriptionAccessMode.EndOfTrialGrace
            && sub.GraceStartedAt is { } trialGrace
            && nowUtc >= trialGrace.AddDays(options.GraceDays))
        {
            events.Add(sub.EnterReadOnly(nowUtc));
        }

        if (sub.Status == SubscriptionStatus.PastDue
            && sub.GraceStartedAt is { } pastDueGrace
            && nowUtc >= pastDueGrace.AddDays(options.PastDueReadOnlyFromDay))
        {
            events.Add(sub.EnterReadOnly(nowUtc));
        }

        if (sub.Status == SubscriptionStatus.ReadOnly && sub.GraceStartedAt is { } graceForSuspend)
        {
            var suspendDay = sub.GraceKind == SubscriptionGraceKind.PastDue
                ? options.PastDueSuspendFromDay
                : options.SuspendDays;
            if (nowUtc >= graceForSuspend.AddDays(suspendDay))
                events.Add(sub.EnterSuspended(nowUtc));
        }

        if (sub.Status == SubscriptionStatus.Suspended && sub.SuspendedSince is { } suspendedSince)
        {
            var retentionDays = sub.GraceKind == SubscriptionGraceKind.PastDue
                ? options.PastDueRetentionDays
                : options.RetentionDaysAfterSuspend;
            if (nowUtc >= suspendedSince.AddDays(retentionDays))
                events.Add(sub.StartRetention(nowUtc));
        }

        return events;
    }

    private static DateTime EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be DateTimeKind.Utc.", nameof(value));
        return value;
    }

    private static void SetProp(StoreSubscription target, string name, object? value)
    {
        var prop = typeof(StoreSubscription).GetProperty(
            name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Missing property {name}.");
        prop.SetValue(target, value);
    }
}
