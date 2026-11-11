namespace ArggonStores.Domain.Enums;

/// <summary>Empty contract table for ADR-0012 hook (no ARCA worker in Slice 1).</summary>
public enum SubscriptionInvoiceHookStatus
{
    Pending = 0,
    Issued = 1,
    Failed = 2,
    /// <summary>
    /// Incomplete receptor profile, or parked for manual review (e.g. outside the CbteFch window).
    /// Not claimable. Appended as 3 so existing 0/1/2 values stay stable (#1266 Architect (c)).
    /// </summary>
    NeedsReceptor = 3
}
