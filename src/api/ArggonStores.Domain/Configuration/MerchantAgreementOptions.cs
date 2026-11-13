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
    public const string DefaultDpaVersion = "2026-11-13-draft-4";
    public const string DefaultCheckboxLabelVersion = "2026-10-28-checkbox-v1";
    public const string DefaultLocale = MerchantAgreementDocument.LocaleEsAr;

    public string TermsVersion { get; set; } = DefaultTermsVersion;
    public string DpaVersion { get; set; } = DefaultDpaVersion;
    public string CheckboxLabelVersion { get; set; } = DefaultCheckboxLabelVersion;
    public string DefaultLocaleCode { get; set; } = DefaultLocale;

    /// <summary>
    /// Config key of the release gate, <see cref="Published"/>. Env var
    /// <c>MerchantAgreement__Published</c>.
    /// </summary>
    public const string PublishedConfigKey = SectionName + ":" + nameof(Published);

    /// <summary>
    /// Release gate on every Merchant Agreement acceptance path
    /// (task-release-merchant-agreement-draft-gate, release plan O6 / G-7; Legal M1 on #1299).
    /// Config key <c>MerchantAgreement:Published</c> (env <c>MerchantAgreement__Published</c>).
    /// It replaces the earlier <c>MerchantAgreement:SelfSignupEnabled</c> key, which is no
    /// longer read: setting the old key does not open anything (fail-closed).
    /// <para>
    /// <b>Default off</b>. While false, the server refuses, before it reads or writes anything:
    /// <c>POST /api/stores/register</c> (400 <c>MerchantAgreement.SelfSignupClosed</c>) and
    /// <c>POST /api/stores/{id}/agreement-acceptance</c> (400
    /// <c>MerchantAgreement.AcceptanceClosed</c>). So nobody can accept the draft Terms/DPA and
    /// no acceptance row is written. <c>GET /api/stores/agreement-versions</c> reports it as
    /// <c>selfSignupOpen</c>.
    /// </para>
    /// <para>
    /// Turning it on needs the lawyer review of the Terms and DPA, the final texts as a new
    /// forward-only seed migration plus a <see cref="TermsVersion"/> / <see cref="DpaVersion"/>
    /// change, and Gonzalo's OK relayed by Agent Lead. Never edit the existing draft seeds and
    /// never commit <c>true</c>. Runbook: <c>docs/runbooks/merchant-agreement-published-gate.md</c>.
    /// </para>
    /// <para>
    /// Accepted values: <c>true</c> or <c>false</c> (any case). <b>Absent means closed</b>
    /// (<c>false</c>). An <b>empty</b> value is not the same as absent: it, like <c>1</c>,
    /// <c>yes</c> or any other non-boolean, fails host startup (ValidateOnStart in
    /// <c>MerchantAgreementOptionsRegistration</c>) so the revision never serves traffic.
    /// To close the gate, remove the setting or set it to <c>false</c>; never set it to empty.
    /// </para>
    /// </summary>
    public bool Published { get; set; }

    public string VersionFor(Enums.MerchantAgreementDocumentType documentType) =>
        documentType switch
        {
            Enums.MerchantAgreementDocumentType.Terms => TermsVersion,
            Enums.MerchantAgreementDocumentType.Dpa => DpaVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(documentType), documentType, null),
        };
}
