namespace ArggonStores.Domain.Enums;

/// <summary>
/// Merchant click-wrap document kinds (#1004). Stored as smallint; CHECK keeps 1–2.
/// </summary>
public enum MerchantAgreementDocumentType : short
{
    Terms = 1,
    Dpa = 2,
}
