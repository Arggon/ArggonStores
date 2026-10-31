namespace ArggonStores.Domain.Enums;

/// <summary>Empty contract table for ADR-0012 hook (no ARCA worker in Slice 1).</summary>
public enum SubscriptionInvoiceHookStatus
{
    Pending = 0,
    Issued = 1,
    Failed = 2
}
