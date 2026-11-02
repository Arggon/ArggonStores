using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Snapshot for <see cref="IStoreAccessEvaluator"/>. AccessMode is carried as a raw int so
/// null / unknown / corrupt values fail closed to BillingOnly (Security).
/// </summary>
public sealed record StoreSubscriptionView(
    SubscriptionStatus Status,
    int? AccessModeRaw,
    DateTime? GraceStartedAt,
    DateTime TrialEndsAt)
{
    public static StoreSubscriptionView From(StoreSubscription sub) =>
        new(
            sub.Status,
            sub.AccessMode.HasValue ? (int)sub.AccessMode.Value : null,
            sub.GraceStartedAt,
            sub.TrialEndsAt);

    /// <summary>Test helper: simulate a corrupt / forward-compat AccessMode int.</summary>
    public static StoreSubscriptionView FromRaw(
        SubscriptionStatus status,
        int? accessModeRaw,
        DateTime? graceStartedAt,
        DateTime trialEndsAt) =>
        new(status, accessModeRaw, graceStartedAt, trialEndsAt);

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
