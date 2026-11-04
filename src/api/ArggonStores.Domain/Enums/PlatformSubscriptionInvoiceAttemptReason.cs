namespace ArggonStores.Domain.Enums;

/// <summary>
/// Controlled reason for a <see cref="Entities.PlatformSubscriptionInvoiceAttempt"/> (#974 Legal).
/// Codes only — no free-text PII/XML.
/// </summary>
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
