using System.Reflection;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>
/// In-memory subscription builders for the #976 sandbox matrix.
/// Uses public domain transitions where they exist; sets
/// <see cref="StoreSubscription.MpPreapprovalId"/> via reflection until
/// Slice 3 adds BindPreapproval (documented — not a production path).
/// </summary>
public static class BillingSandboxFixtures
{
    public static readonly Guid DefaultStoreId = Guid.Parse("976b0001-0000-4000-8000-000000000001");

    /// <summary>Trial just started (no card).</summary>
    public static StoreSubscription Trial(
        DateTime trialStartedAtUtc,
        Guid? storeId = null,
        Guid? planId = null) =>
        StoreSubscription.CreateTrial(
            storeId ?? DefaultStoreId,
            EnsureUtc(trialStartedAtUtc),
            planId ?? SubscriptionPlan.SeedIds.B0);

    /// <summary>
    /// End-of-trial AwaitingPaymentMethod with EndOfTrialGrace
    /// (GraceStartedAt = TrialEndsAt). Clocks: 7 / 14 / 90.
    /// </summary>
    public static StoreSubscription EndOfTrialAwaiting(DateTime trialStartedAtUtc, Guid? storeId = null)
    {
        var sub = Trial(trialStartedAtUtc, storeId);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        return sub;
    }

    /// <summary>
    /// Active + primer contrato oneroso (<see cref="StoreSubscription.CurrentPeriodStart"/>)
    /// + linked preapproval via <see cref="StoreSubscription.LinkMpPreapproval"/> (#745 R3).
    /// </summary>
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

    /// <summary>
    /// Active store with a bound sandbox preapproval id.
    /// MpPreapprovalId set via reflection until Slice 3 BindPreapproval.
    /// </summary>
    public static StoreSubscription ActiveWithPreapproval(
        DateTime trialStartedAtUtc,
        string preapprovalId,
        Guid? storeId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preapprovalId);
        var sub = Trial(trialStartedAtUtc, storeId);
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);
        sub.TransitionToActiveClearingAccessMode(sub.TrialEndsAt.AddDays(1));
        SetProp(sub, nameof(StoreSubscription.MpPreapprovalId), preapprovalId);
        return sub;
    }

    /// <summary>
    /// Active → PastDue on first decline. Paying clocks (Option B): 10 / 15 / 30 / 90.
    /// </summary>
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

    /// <summary>Default <see cref="BillingOptions"/> with Gonzalo-approved clocks.</summary>
    public static BillingOptions ApprovedClocks() => new()
    {
        SubscriptionsEnabled = true,
        // Trial path
        GraceDays = 7,
        SuspendDays = 14,
        RetentionDaysAfterSuspend = 90,
        TrialReminderDaysBeforeEnd = [14, 7, 1],
        // Paying PastDue Option B
        PastDueGraceDays = 10,
        PastDueReadOnlyFromDay = 15,
        PastDueSuspendFromDay = 30,
        PastDueRetentionDays = 90,
        BandUpgradeNoticeDays = 15,
        BandDowngradeCycles = 2,
        GmvWindowDays = 90,
    };

    /// <summary>
    /// Advance an end-of-trial or PastDue subscription through gap clocks
    /// using the approved day thresholds (domain only — no hosted job).
    /// </summary>
    public static IReadOnlyList<StoreSubscriptionEvent> DriveGapClocks(
        StoreSubscription sub,
        DateTime nowUtc,
        BillingOptions? options = null)
    {
        options ??= ApprovedClocks();
        EnsureUtc(nowUtc);
        var events = new List<StoreSubscriptionEvent>();

        // Trial path: Awaiting(EndOfTrialGrace) → ReadOnly at +GraceDays (7).
        if (sub.Status == SubscriptionStatus.AwaitingPaymentMethod
            && sub.AccessMode == SubscriptionAccessMode.EndOfTrialGrace
            && sub.GraceStartedAt is { } trialGrace
            && nowUtc >= trialGrace.AddDays(options.GraceDays))
        {
            events.Add(sub.EnterReadOnly(nowUtc));
        }

        // Paying PastDue: → ReadOnly at +PastDueReadOnlyFromDay (15).
        if (sub.Status == SubscriptionStatus.PastDue
            && sub.GraceStartedAt is { } pastDueGrace
            && nowUtc >= pastDueGrace.AddDays(options.PastDueReadOnlyFromDay))
        {
            events.Add(sub.EnterReadOnly(nowUtc));
        }

        // ReadOnly → Suspended (trial +14 from GraceStartedAt; PastDue +30).
        if (sub.Status == SubscriptionStatus.ReadOnly && sub.GraceStartedAt is { } graceForSuspend)
        {
            var suspendDay = sub.GraceKind == SubscriptionGraceKind.PastDue
                ? options.PastDueSuspendFromDay
                : options.SuspendDays;
            if (nowUtc >= graceForSuspend.AddDays(suspendDay))
                events.Add(sub.EnterSuspended(nowUtc));
        }

        // Suspended → Cancelled/retention after retention days from SuspendedSince.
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
