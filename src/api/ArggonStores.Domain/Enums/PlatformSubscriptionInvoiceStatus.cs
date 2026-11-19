namespace ArggonStores.Domain.Enums;

/// <summary>
/// Platform Factura C / NC lifecycle (design-974 §9.1; #974 Unknown leaf).
/// Terminal success = <see cref="Authorized"/> only.
/// <see cref="Unknown"/> holds <c>CbteNro</c> after WSFE timeout / ambiguous result until FECompConsultar resolves.
/// </summary>
public enum PlatformSubscriptionInvoiceStatus
{
    PendingManual = 0,
    Requesting = 1,
    Authorized = 2,
    Rejected = 3,
    Failed = 4,
    /// <summary>WSFE timeout / unparseable: number stays reserved until consult resolves to Authorized or Rejected.</summary>
    Unknown = 5,
}
