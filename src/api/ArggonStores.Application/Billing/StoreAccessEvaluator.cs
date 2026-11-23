using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;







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

        if (now < graceEnd)
            return StoreAccessCapabilities.Full();

        if (now >= graceStart.AddDays(_options.SuspendDays))
            return StoreAccessCapabilities.BillingSupportExportOnly();
        return StoreAccessCapabilities.ReadOnlyCaps();
    }

    private StoreAccessCapabilities EvaluatePastDueGrace(StoreSubscriptionView sub, DateTime now)
    {


        if (sub.GraceStartedAt is not { } start)
            return StoreAccessCapabilities.ReadOnlyCaps();



        if (now >= start.AddDays(_options.PastDueSuspendFromDay))
            return StoreAccessCapabilities.BillingSupportExportOnly();

        if (now < start.AddDays(_options.PastDueReadOnlyFromDay))
            return StoreAccessCapabilities.Full();
        return StoreAccessCapabilities.ReadOnlyCaps();
    }

    private StoreAccessCapabilities EvaluateReadOnly(StoreSubscriptionView sub, DateTime now)
    {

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
