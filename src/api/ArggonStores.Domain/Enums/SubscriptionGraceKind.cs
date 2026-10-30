namespace ArggonStores.Domain.Enums;

/// <summary>
/// Which gap-clock policy owns the current grace/retention path on
/// <see cref="Entities.StoreSubscription"/>. Set in the domain transition that starts the
/// path; kept through ReadOnly / Suspended / retention; cleared on recovery to Active.
/// Nullable when the store is not on a grace/gap path (e.g. Trial, Active).
/// </summary>
public enum SubscriptionGraceKind
{
    EndOfTrial = 0,
    PastDue = 1,
}
