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
    public string? Cuit { get; init; }
    public bool IsActive { get; init; }
    public bool IsFederated { get; init; }
    public string? ExternalStorefrontUrl { get; init; }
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

    public string? LegalName { get; init; }
    public string? Cuit { get; init; }

    public bool DeliveryEnabled { get; init; } = true;
    public bool MercadoPagoEnabled { get; init; } = true;
    public bool IsFederated { get; init; }
    public string? ExternalStorefrontUrl { get; init; }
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
    [MaxLength(20)]
    public string Cuit { get; set; } = string.Empty;
    [MaxLength(200)]
    public string? LegalName { get; set; }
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

    public bool AcceptTerms { get; set; }

    public bool AcceptDpa { get; set; }

    public string? Locale { get; set; }

    public string? DataTransferConsentVersion { get; set; }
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
    public bool IsFederated { get; init; }
    public string? ExternalStorefrontUrl { get; init; }
}

public record MerchantAgreementCurrentVersionsDto
{
    public string TermsVersion { get; init; } = string.Empty;
    public string DpaVersion { get; init; } = string.Empty;
    public string Locale { get; init; } = "es-AR";
    public string TermsSha256 { get; init; } = string.Empty;
    public string DpaSha256 { get; init; } = string.Empty;
    public string CheckboxLabelVersion { get; init; } = string.Empty;
    public string TermsDocumentPath { get; init; } = "docs/es-AR/legal/acuerdo-con-el-comercio.md";
    public string DpaDocumentPath { get; init; } = "docs/es-AR/legal/anexo-encargado-tratamiento.md";
    public bool SelfSignupOpen { get; init; }
}

public static class MerchantAgreementErrorCodes
{
    public const string SelfSignupClosed = "MerchantAgreement.SelfSignupClosed";

    public const string AcceptanceClosed = "MerchantAgreement.AcceptanceClosed";

    public const string DetailEnKey = "detailEn";

    public const string SelfSignupClosedDetailEn =
        "Store signup from the site is closed for now.";

    public const string AcceptanceClosedDetailEn =
        "Acceptance of the Merchant Agreement and its Annex A (DPA) is closed for now.";
}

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

public record MerchantAgreementAcceptedDocumentDto
{
    public string Version { get; init; } = string.Empty;
    public string Locale { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public DateTimeOffset AcceptedAtUtc { get; init; }
    public string BodyText { get; init; } = string.Empty;
}

public record AcceptMerchantAgreementDto
{
    public bool AcceptTerms { get; set; }
    public bool AcceptDpa { get; set; }
    public string? Locale { get; set; }
}
