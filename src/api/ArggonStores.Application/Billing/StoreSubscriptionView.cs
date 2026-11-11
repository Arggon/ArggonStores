using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Snapshot for <see cref="IStoreAccessEvaluator"/>. AccessMode is carried as a raw int so
/// null / unknown / corrupt values fail closed to BillingOnly (Security).
/// GraceKind is raw for the same reason; used when Status is ReadOnly to soft-enforce
/// Suspended caps if the gap job has not yet flipped Status (#973 PD3).
/// </summary>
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

    /// <summary>Test helper: simulate a corrupt / forward-compat AccessMode int.</summary>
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
