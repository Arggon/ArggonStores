using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Configuration;







public sealed class MerchantAgreementOptions
{
    public const string SectionName = "MerchantAgreement";

    public const string DefaultTermsVersion = "2026-11-14-draft-4";
    public const string DefaultDpaVersion = "2026-11-13-draft-4";
    public const string DefaultCheckboxLabelVersion = "2026-10-28-checkbox-v1";
    public const string DefaultLocale = MerchantAgreementDocument.LocaleEsAr;

    public string TermsVersion { get; set; } = DefaultTermsVersion;
    public string DpaVersion { get; set; } = DefaultDpaVersion;
    public string CheckboxLabelVersion { get; set; } = DefaultCheckboxLabelVersion;
    public string DefaultLocaleCode { get; set; } = DefaultLocale;





    public const string PublishedConfigKey = SectionName + ":" + nameof(Published);





























    public bool Published { get; set; }

    public string VersionFor(Enums.MerchantAgreementDocumentType documentType) =>
        documentType switch
        {
            Enums.MerchantAgreementDocumentType.Terms => TermsVersion,
            Enums.MerchantAgreementDocumentType.Dpa => DpaVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(documentType), documentType, null),
        };
}
