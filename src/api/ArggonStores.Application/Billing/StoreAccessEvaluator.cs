using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Pure capability matrix. No I/O. Null/unknown AccessMode under AwaitingPaymentMethod →
/// BillingOnly / deny mutating (Security fail-closed). PastDue uses Option B clocks
/// (#1032 / design-972): full until ReadOnlyFromDay (15), Suspended caps at SuspendFromDay
/// (30) even if Status has not yet flipped (gap-job lag soft-enforce, #973 PD3).
/// </summary>
public sealed class StoreAccessEvaluator : IStoreAccessEvaluator
{
    private readonly BillingOptions _options;

    public StoreAccessEvaluator(IOptions<BillingOptions> options)
    {
        _options = options.Value;
    }

    public StoreAccessCapabilities Evaluate(StoreSubscriptionView sub, DateTime utcNow)
    {
        var now = utcNow.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)
            : utcNow.ToUniversalTime();

        return sub.Status switch
        {
            SubscriptionStatus.Trial => StoreAccessCapabilities.Full(),
            SubscriptionStatus.Active => StoreAccessCapabilities.Full(),
            SubscriptionStatus.PastDue => EvaluatePastDueGrace(sub, now),
            SubscriptionStatus.AwaitingPaymentMethod => EvaluateAwaiting(sub, now),
            SubscriptionStatus.ReadOnly => EvaluateReadOnly(sub, now),
            SubscriptionStatus.Suspended => StoreAccessCapabilities.BillingSupportExportOnly(),
            SubscriptionStatus.Cancelled => StoreAccessCapabilities.BillingSupportExportOnly(),
            _ => StoreAccessCapabilities.BillingSupportExportOnly(),
        };
    }

    private StoreAccessCapabilities EvaluateAwaiting(StoreSubscriptionView sub, DateTime now)
    {
        if (!sub.TryGetKnownAccessMode(out var mode) || mode is null)
        {
            // Security: null or unknown → BillingOnly / deny mutating.
            return StoreAccessCapabilities.BillingSupportExportOnly();
        }

        return mode.Value switch
        {
            SubscriptionAccessMode.BillingOnly => StoreAccessCapabilities.BillingSupportExportOnly(),
            SubscriptionAccessMode.EndOfTrialGrace => EvaluateEndOfTrialGrace(sub, now),
            _ => StoreAccessCapabilities.BillingSupportExportOnly(),
        };
    }

    private StoreAccessCapabilities EvaluateEndOfTrialGrace(StoreSubscriptionView sub, DateTime now)
    {
        var graceStart = sub.GraceStartedAt ?? sub.TrialEndsAt;
        var graceEnd = graceStart.AddDays(_options.GraceDays);
        // Inclusive threshold: full while now < GraceStartedAt + GraceDays; ReadOnly when now >= …
        if (now < graceEnd)
            return StoreAccessCapabilities.Full();
        // Soft-enforce Suspended if past SuspendDays while Status still Awaiting (gap lag).
        if (now >= graceStart.AddDays(_options.SuspendDays))
            return StoreAccessCapabilities.BillingSupportExportOnly();
        return StoreAccessCapabilities.ReadOnlyCaps();
    }

    private StoreAccessCapabilities EvaluatePastDueGrace(StoreSubscriptionView sub, DateTime now)
    {
        // Option B (#1032): full until ReadOnlyFromDay (15); GraceDays (10) is messaging only.
        // Security / ADR-0011: null GraceStartedAt must fail closed (not Full).
        if (sub.GraceStartedAt is not { } start)
            return StoreAccessCapabilities.ReadOnlyCaps();

        // Soft-enforce Suspended caps if past SuspendFromDay while Status still PastDue
        // (gap job lag) — design-972 §4.1 / PD3.
        if (now >= start.AddDays(_options.PastDueSuspendFromDay))
            return StoreAccessCapabilities.BillingSupportExportOnly();

        if (now < start.AddDays(_options.PastDueReadOnlyFromDay))
            return StoreAccessCapabilities.Full();
        return StoreAccessCapabilities.ReadOnlyCaps();
    }

    private StoreAccessCapabilities EvaluateReadOnly(StoreSubscriptionView sub, DateTime now)
    {
        // Soft-enforce Suspended when clocks say so but Status has not flipped yet.
        if (sub.GraceStartedAt is { } start && sub.GraceKindRaw is int raw
            && Enum.IsDefined(typeof(SubscriptionGraceKind), raw))
        {
            var suspendDay = (SubscriptionGraceKind)raw switch
            {
                SubscriptionGraceKind.EndOfTrial => _options.SuspendDays,
                SubscriptionGraceKind.PastDue => _options.PastDueSuspendFromDay,
                _ => (int?)null,
            };
            if (suspendDay is int d && now >= start.AddDays(d))
                return StoreAccessCapabilities.BillingSupportExportOnly();
        }

        return StoreAccessCapabilities.ReadOnlyCaps();
    }
}
