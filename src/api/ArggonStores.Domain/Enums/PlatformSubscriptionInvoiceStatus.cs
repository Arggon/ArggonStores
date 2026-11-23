namespace ArggonStores.Domain.Enums;






public enum PlatformSubscriptionInvoiceStatus
{
    PendingManual = 0,
    Requesting = 1,
    Authorized = 2,
    Rejected = 3,
    Failed = 4,

    Unknown = 5,
}
