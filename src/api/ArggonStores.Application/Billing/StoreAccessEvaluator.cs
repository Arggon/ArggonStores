using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Pure capability matrix. No I/O. Null/unknown AccessMode under AwaitingPaymentMethod →
/// BillingOnly / deny mutating (Security fail-closed). PastDue uses Option B ReadOnlyFromDay
/// (#1032), not trial GraceDays.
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
            SubscriptionStatus.ReadOnly => StoreAccessCapabilities.ReadOnlyCaps(),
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
        return StoreAccessCapabilities.ReadOnlyCaps();
    }

    private StoreAccessCapabilities EvaluatePastDueGrace(StoreSubscriptionView sub, DateTime now)
    {
        // Option B (#1032): full until ReadOnlyFromDay (15); GraceDays (10) is messaging only.
        // Security / ADR-0011: null GraceStartedAt must fail closed (not Full).
        if (sub.GraceStartedAt is not { } start)
            return StoreAccessCapabilities.ReadOnlyCaps();

        if (now < start.AddDays(_options.PastDueReadOnlyFromDay))
            return StoreAccessCapabilities.Full();
        return StoreAccessCapabilities.ReadOnlyCaps();
    }
}
