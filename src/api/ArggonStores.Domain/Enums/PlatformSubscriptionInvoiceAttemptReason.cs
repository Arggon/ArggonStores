namespace ArggonStores.Domain.Enums;





public enum PlatformSubscriptionInvoiceAttemptReason
{
    Unspecified = 0,
    WsfeTimeout = 1,
    WsfeUnparseable = 2,
    ConsultFailed = 3,
    NeverReceived = 4,
    AuthorizedAdopted = 5,
    ClearRejectedR = 6,
}
