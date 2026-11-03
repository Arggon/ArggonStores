namespace ArggonStores.Domain.Enums;

/// <summary>Platform Factura C lifecycle (design-974 §9.1). Terminal success = <see cref="Authorized"/> only.</summary>
public enum PlatformSubscriptionInvoiceStatus
{
    PendingManual = 0,
    Requesting = 1,
    Authorized = 2,
    Rejected = 3,
    Failed = 4,
}
