using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Configuration;

/// <summary>
/// Published Merchant Agreement + DPA version ids (#1004). Server-owned: never take the
/// version string, SHA-256, or checkbox label version from the client. Defaults match the
/// draft banners in <c>docs/es-AR/legal/</c> and the seeded <c>MerchantAgreementDocuments</c>
/// snapshots. Override via config when Legal publishes a new version.
/// </summary>
public sealed class MerchantAgreementOptions
{
    public const string SectionName = "MerchantAgreement";

    public const string DefaultTermsVersion = "2026-10-29-draft-1017";
    public const string DefaultDpaVersion = "2026-10-31-draft-1062";
    public const string DefaultCheckboxLabelVersion = "2026-10-28-checkbox-v1";
    public const string DefaultLocale = MerchantAgreementDocument.LocaleEsAr;

    public string TermsVersion { get; set; } = DefaultTermsVersion;
    public string DpaVersion { get; set; } = DefaultDpaVersion;
    public string CheckboxLabelVersion { get; set; } = DefaultCheckboxLabelVersion;
    public string DefaultLocaleCode { get; set; } = DefaultLocale;

    public string VersionFor(Enums.MerchantAgreementDocumentType documentType) =>
        documentType switch
        {
            Enums.MerchantAgreementDocumentType.Terms => TermsVersion,
            Enums.MerchantAgreementDocumentType.Dpa => DpaVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(documentType), documentType, null),
        };
}
