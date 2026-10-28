namespace ArggonStores.Domain.Configuration;

/// <summary>
/// Published Merchant Agreement + DPA version ids (#1004). Server-owned: never take the
/// version string from the client. Defaults match the draft banners in
/// <c>docs/es-AR/legal/</c>. Override via config (<c>MerchantAgreement:TermsVersion</c> /
/// <c>DpaVersion</c>) when Legal publishes a new version; bumping either value requires
/// every store to re-accept that document before signup/reactivation gates pass.
/// </summary>
public sealed class MerchantAgreementOptions
{
    public const string SectionName = "MerchantAgreement";

    /// <summary>Draft banner in docs/es-AR/legal/acuerdo-con-el-comercio.md until lawyer publish.</summary>
    public const string DefaultTermsVersion = "2026-10-28-draft-744";

    /// <summary>Draft banner in docs/es-AR/legal/anexo-encargado-tratamiento.md until lawyer publish.</summary>
    public const string DefaultDpaVersion = "2026-10-28-draft-744";

    public string TermsVersion { get; set; } = DefaultTermsVersion;

    public string DpaVersion { get; set; } = DefaultDpaVersion;

    public string VersionFor(Enums.MerchantAgreementDocumentType documentType) =>
        documentType switch
        {
            Enums.MerchantAgreementDocumentType.Terms => TermsVersion,
            Enums.MerchantAgreementDocumentType.Dpa => DpaVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(documentType), documentType, null),
        };
}
