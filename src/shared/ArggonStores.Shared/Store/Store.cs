using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Shared.Store;

public record StoreDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Hours { get; init; }
    public string? LogoUrl { get; init; }
    public string? FooterMessage { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string Subdomain { get; init; } = string.Empty;
    public string? Cuit { get; init; }
    public string? LegalName { get; init; }
    public string? IvaCondition { get; init; }
    public string? GrossIncomeNumber { get; init; }
    public DateOnly? ActivityStartDate { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public record StoreSummaryDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? LogoUrl { get; init; }
    public string? FooterMessage { get; init; }
    public string? Address { get; init; }
    public string Subdomain { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}

public record PublicStoreDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Hours { get; init; }
    public string? LogoUrl { get; init; }
    public string? FooterMessage { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string Subdomain { get; init; } = string.Empty;
    public string CurrencySymbol { get; init; } = string.Empty;
    public string CurrencyCode { get; init; } = string.Empty;

    // Merchant legal identification shown to buyers (Ley 24.240 art. 4; consumer
    // e-commerce gates). Nullable on purpose: the store may not have completed its
    // fiscal profile, and the UI falls back to the store name without inventing data.
    public string? LegalName { get; init; }
    public string? Cuit { get; init; }

    // Commerce capability flags (spec store-commerce-capabilities-140). Defaults
    // are TRUE on purpose: an older cached payload or an older WASM client that
    // never sees these fields keeps today's behavior (fail open at the UI), while
    // the API itself keeps failing closed server-side.
    public bool DeliveryEnabled { get; init; } = true;
    public bool MercadoPagoEnabled { get; init; } = true;
}

public record CreateStoreDto
{
    [Required]
    [RegularExpression(@".*\S.*")]
    public string Name { get; set; } = string.Empty;
    [Required]
    [RegularExpression(@".*\S.*")]
    public string Address { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Hours { get; set; }
    public string? LogoUrl { get; set; }
    public string? FooterMessage { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    [Required]
    [RegularExpression(@".*\S.*")]
    public string Subdomain { get; set; } = string.Empty;
    [Required]
    [RegularExpression(@".*\S.*")]
    public string? OwnerUsername { get; set; }
    [Required]
    [RegularExpression(@".*\S.*")]
    public string? OwnerPassword { get; set; }

    /// <summary>
    /// Client must send true after showing the current Merchant Agreement (#1004).
    /// Version is assigned server-side; a client-supplied version is ignored.
    /// </summary>
    public bool AcceptTerms { get; set; }

    /// <summary>
    /// Client must send true after showing the current DPA annex (#1004).
    /// Version is assigned server-side; a client-supplied version is ignored.
    /// </summary>
    public bool AcceptDpa { get; set; }

    /// <summary>
    /// Locale of the legal text shown (es-AR or en). Defaults to es-AR when omitted.
    /// </summary>
    public string? Locale { get; set; }
}

public record UpdateStoreDto
{
    public string? Name { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Hours { get; set; }
    public string? LogoUrl { get; set; }
    public string? FooterMessage { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Subdomain { get; set; }
    public bool? IsActive { get; set; }

    // Fiscal data: null = unchanged, "" = clear (IvaCondition/ActivityStartDate use the Clear flags).
    public string? Cuit { get; set; }
    public string? LegalName { get; set; }
    public string? IvaCondition { get; set; }
    public string? GrossIncomeNumber { get; set; }
    public DateOnly? ActivityStartDate { get; set; }
    public bool ClearActivityStartDate { get; set; }
}

public record RegisterStoreResponseDto
{
    public Guid StoreId { get; init; }
    public Guid UserId { get; init; }
}

public record SearchResult
{
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public decimal Price { get; init; }
    public string UnitType { get; init; } = string.Empty;
    public List<StoreProductResult> Stores { get; init; } = [];
}

public record StoreProductResult
{
    public Guid StoreId { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public string Subdomain { get; init; } = string.Empty;
    public decimal Stock { get; init; }
    public decimal Price { get; init; }
    public double? Distance { get; init; }
}

/// <summary>Published version ids the UI must show and require checkboxes for (#1004 / #975).</summary>
public record MerchantAgreementCurrentVersionsDto
{
    public string TermsVersion { get; init; } = string.Empty;
    public string DpaVersion { get; init; } = string.Empty;
    public string Locale { get; init; } = "es-AR";
    /// <summary>Server-resolved SHA-256 of the published Terms text for <see cref="Locale"/>.</summary>
    public string TermsSha256 { get; init; } = string.Empty;
    /// <summary>Server-resolved SHA-256 of the published DPA text for <see cref="Locale"/>.</summary>
    public string DpaSha256 { get; init; } = string.Empty;
    /// <summary>Server-owned checkbox wording version; UI must start unticked.</summary>
    public string CheckboxLabelVersion { get; init; } = string.Empty;
    /// <summary>Repo-relative path of the Merchant Agreement draft for this locale.</summary>
    public string TermsDocumentPath { get; init; } = "docs/es-AR/legal/acuerdo-con-el-comercio.md";
    /// <summary>Repo-relative path of the DPA annex draft for this locale.</summary>
    public string DpaDocumentPath { get; init; } = "docs/es-AR/legal/anexo-encargado-tratamiento.md";
    /// <summary>
    /// Whether the server accepts self-signup and agreement acceptances (<c>MerchantAgreement:Published</c>).
    /// Defaults to false so an older server or a missing field reads as closed (fail-closed).
    /// </summary>
    public bool SelfSignupOpen { get; init; }
}

/// <summary>Stable error codes for Merchant Agreement / self-signup rejections.</summary>
public static class MerchantAgreementErrorCodes
{
    /// <summary>Self-signup is closed by the default-off release gate (draft Terms/DPA).</summary>
    public const string SelfSignupClosed = "MerchantAgreement.SelfSignupClosed";

    /// <summary>
    /// <c>POST /api/stores/{id}/agreement-acceptance</c> refused by the same default-off gate
    /// (<c>MerchantAgreement:Published</c>): the Terms/DPA are drafts, so nothing is recorded.
    /// </summary>
    public const string AcceptanceClosed = "MerchantAgreement.AcceptanceClosed";

    /// <summary>
    /// ProblemDetails extension carrying an English version of the closed-gate message next to the
    /// es-AR <c>detail</c> (Legal's copy, unchanged). Clients still key off the code.
    /// </summary>
    public const string DetailEnKey = "detailEn";

    /// <summary>English counterpart of the es-AR <see cref="SelfSignupClosed"/> message.</summary>
    public const string SelfSignupClosedDetailEn =
        "Store signup is closed for now: the Merchant Agreement and its Annex A (DPA) are still drafts and not in force.";

    /// <summary>English counterpart of the es-AR <see cref="AcceptanceClosed"/> message.</summary>
    public const string AcceptanceClosedDetailEn =
        "Acceptance of the Merchant Agreement and its Annex A (DPA) is closed: they are drafts and not in force.";
}

/// <summary>Whether the store has accepted the currently published Terms and DPA versions.</summary>
public record MerchantAgreementAcceptanceStatusDto
{
    public string CurrentTermsVersion { get; init; } = string.Empty;
    public string CurrentDpaVersion { get; init; } = string.Empty;
    public string? AcceptedTermsVersion { get; init; }
    public string? AcceptedDpaVersion { get; init; }
    public string? AcceptedTermsSha256 { get; init; }
    public string? AcceptedDpaSha256 { get; init; }
    public string? AcceptedTermsLocale { get; init; }
    public string? AcceptedDpaLocale { get; init; }
    public DateTimeOffset? TermsAcceptedAtUtc { get; init; }
    public DateTimeOffset? DpaAcceptedAtUtc { get; init; }
    public bool TermsCurrent { get; init; }
    public bool DpaCurrent { get; init; }
    public bool AllCurrent { get; init; }
}

/// <summary>
/// Exact Merchant Agreement (Terms) text the store accepted — durable medium for Managers (#1064b).
/// Body is the published snapshot tied to the acceptance row (version + locale + SHA-256).
/// </summary>
public record MerchantAgreementAcceptedDocumentDto
{
    public string Version { get; init; } = string.Empty;
    public string Locale { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public DateTimeOffset AcceptedAtUtc { get; init; }
    public string BodyText { get; init; } = string.Empty;
}

/// <summary>
/// Client only sends accepted=true flags and the locale shown; versions, SHA-256 and
/// checkbox label version are server-assigned (#1004). Checkbox must start unticked in UI.
/// </summary>
public record AcceptMerchantAgreementDto
{
    public bool AcceptTerms { get; set; }
    public bool AcceptDpa { get; set; }
    /// <summary>Locale of the text shown (es-AR or en). Defaults to es-AR.</summary>
    public string? Locale { get; set; }
}
