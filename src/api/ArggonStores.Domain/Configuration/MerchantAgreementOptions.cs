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

    public const string DefaultTermsVersion = "2026-11-02-draft-3";
    public const string DefaultDpaVersion = "2026-10-31-draft-2";
    public const string DefaultCheckboxLabelVersion = "2026-10-28-checkbox-v1";
    public const string DefaultLocale = MerchantAgreementDocument.LocaleEsAr;

    public string TermsVersion { get; set; } = DefaultTermsVersion;
    public string DpaVersion { get; set; } = DefaultDpaVersion;
    public string CheckboxLabelVersion { get; set; } = DefaultCheckboxLabelVersion;
    public string DefaultLocaleCode { get; set; } = DefaultLocale;

    /// <summary>
    /// Release gate on the self-signup / Merchant Agreement acceptance step
    /// (task-release-merchant-agreement-draft-gate, release plan O6 / G-7).
    /// Config key <c>MerchantAgreement:SelfSignupEnabled</c> (env
    /// <c>MerchantAgreement__SelfSignupEnabled</c>). <b>Default off</b>: while false,
    /// <c>POST /api/stores/register</c> refuses every self-signup before it reads or writes
    /// anything, so nobody can accept the draft Terms/DPA. Turning it on needs the lawyer
    /// review of the Terms and DPA plus Gonzalo's OK, and ships with the final texts as a new
    /// forward-only seed migration and a <see cref="TermsVersion"/> / <see cref="DpaVersion"/>
    /// config change. Never edit the existing draft seeds.
    /// <para>
    /// Accepted values: <c>true</c> or <c>false</c> (any case). <b>Absent means closed</b>
    /// (<c>false</c>). An <b>empty</b> value is not the same as absent: it, like <c>1</c>,
    /// <c>yes</c> or any other non-boolean, fails host startup (ValidateOnStart in
    /// <c>MerchantAgreementOptionsRegistration</c>) so the revision never serves traffic.
    /// To close the gate, remove the setting or set it to <c>false</c>; never set it to empty.
    /// </para>
    /// </summary>
    public bool SelfSignupEnabled { get; set; }

    public string VersionFor(Enums.MerchantAgreementDocumentType documentType) =>
        documentType switch
        {
            Enums.MerchantAgreementDocumentType.Terms => TermsVersion,
            Enums.MerchantAgreementDocumentType.Dpa => DpaVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(documentType), documentType, null),
        };
}
