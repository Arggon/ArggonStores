namespace ArggonStores.Domain.Enums;

/// <summary>
/// Seller platform subscription lifecycle (#973 / ADR-0011).
/// Persisted as int; PostgreSQL CHECK lists the seven values (see Slice 1 migration).
/// </summary>
public enum SubscriptionStatus
{
    Trial = 0,
    Active = 1,
    AwaitingPaymentMethod = 2,
    PastDue = 3,
    ReadOnly = 4,
    Suspended = 5,
    Cancelled = 6
}
