using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing;







public sealed record StoreSubscriptionView(
    SubscriptionStatus Status,
    int? AccessModeRaw,
    DateTime? GraceStartedAt,
    DateTime TrialEndsAt,
    int? GraceKindRaw = null)
{
    public static StoreSubscriptionView From(StoreSubscription sub) =>
        new(
            sub.Status,
            sub.AccessMode.HasValue ? (int)sub.AccessMode.Value : null,
            sub.GraceStartedAt,
            sub.TrialEndsAt,
            sub.GraceKind.HasValue ? (int)sub.GraceKind.Value : null);


    public static StoreSubscriptionView FromRaw(
        SubscriptionStatus status,
        int? accessModeRaw,
        DateTime? graceStartedAt,
        DateTime trialEndsAt,
        int? graceKindRaw = null) =>
        new(status, accessModeRaw, graceStartedAt, trialEndsAt, graceKindRaw);

    public bool TryGetKnownAccessMode(out SubscriptionAccessMode? mode)
    {
        if (AccessModeRaw is null)
        {
            mode = null;
            return true;
        }

        if (Enum.IsDefined(typeof(SubscriptionAccessMode), AccessModeRaw.Value))
        {
            mode = (SubscriptionAccessMode)AccessModeRaw.Value;
            return true;
        }

        mode = null;
        return false;
    }
}
