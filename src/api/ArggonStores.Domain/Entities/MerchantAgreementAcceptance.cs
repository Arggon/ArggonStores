using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only click-wrap acceptance of the Merchant Agreement (Terms) or DPA annex (#1004).
/// Rows are never updated or deleted. Version, SHA-256, locale and checkbox label version are
/// assigned by the server from published snapshots — never from the client. Excluded from the
/// 90-day operational purge (#1003) and from store-delete cascades (FK Restrict); retain 5 years
/// after the commercial relationship ends (lawyer to confirm; CCyC art. 2560 provisional).
/// </summary>
public sealed class MerchantAgreementAcceptance : ITenantScoped
{
    public const int DocumentVersionMaxLength = 64;
    public const int IpAddressMaxLength = 64;
    public const int UserAgentMaxLength = 512;
    public const int LocaleMaxLength = MerchantAgreementDocument.LocaleMaxLength;
    public const int Sha256HexLength = MerchantAgreementDocument.Sha256HexLength;
    public const int CheckboxLabelVersionMaxLength = 64;

    private MerchantAgreementAcceptance()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid UserId { get; private set; }
    public MerchantAgreementDocumentType DocumentType { get; private set; }
    public string DocumentVersion { get; private set; } = string.Empty;
    /// <summary>SHA-256 (hex) of the exact published UTF-8 text accepted; server-resolved.</summary>
    public string DocumentSha256 { get; private set; } = string.Empty;
    /// <summary>Locale of the text shown (es-AR authoritative, or en).</summary>
    public string Locale { get; private set; } = string.Empty;
    /// <summary>Role of the accepting user at the time of acceptance (<see cref="UserRole"/>).</summary>
    public UserRole AcceptedByRole { get; private set; }
    /// <summary>Server-owned checkbox wording version id.</summary>
    public string CheckboxLabelVersion { get; private set; } = string.Empty;
    /// <summary>
    /// Product contract: checkbox must start unticked in the UI. Always recorded as true by the
    /// server (never trusted from the client).
    /// </summary>
    public bool CheckboxStartedUnticked { get; private set; }
    public DateTime AcceptedAtUtc { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }

    public static MerchantAgreementAcceptance Create(
        Guid storeId,
        Guid userId,
        MerchantAgreementDocumentType documentType,
        string documentVersion,
        string documentSha256,
        string locale,
        UserRole acceptedByRole,
        string checkboxLabelVersion,
        DateTime acceptedAtUtc,
        string? ipAddress = null,
        string? userAgent = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("Store id is required.");
        if (userId == Guid.Empty)
            throw new DomainValidationException("User id is required.");
        if (documentType is not (MerchantAgreementDocumentType.Terms or MerchantAgreementDocumentType.Dpa))
            throw new DomainValidationException("Document type is invalid.");
        if (string.IsNullOrWhiteSpace(documentVersion))
            throw new DomainValidationException("Document version is required.");
        if (string.IsNullOrWhiteSpace(documentSha256))
            throw new DomainValidationException("Document SHA-256 is required.");
        if (string.IsNullOrWhiteSpace(checkboxLabelVersion))
            throw new DomainValidationException("Checkbox label version is required.");
        if (!Enum.IsDefined(acceptedByRole))
            throw new DomainValidationException("Accepted-by role is invalid.");

        var version = documentVersion.Trim();
        if (version.Length > DocumentVersionMaxLength)
            throw new DomainValidationException($"Document version must be at most {DocumentVersionMaxLength} characters.");

        var sha = documentSha256.Trim().ToLowerInvariant();
        if (sha.Length != Sha256HexLength || !IsHex64(sha))
            throw new DomainValidationException("Document SHA-256 must be a 64-char lowercase hex digest.");

        var loc = MerchantAgreementDocument.NormalizeLocale(locale);
        var label = checkboxLabelVersion.Trim();
        if (label.Length > CheckboxLabelVersionMaxLength)
            throw new DomainValidationException($"Checkbox label version must be at most {CheckboxLabelVersionMaxLength} characters.");

        return new MerchantAgreementAcceptance
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            UserId = userId,
            DocumentType = documentType,
            DocumentVersion = version,
            DocumentSha256 = sha,
            Locale = loc,
            AcceptedByRole = acceptedByRole,
            CheckboxLabelVersion = label,
            CheckboxStartedUnticked = true,
            AcceptedAtUtc = acceptedAtUtc,
            IpAddress = Truncate(ipAddress, IpAddressMaxLength),
            UserAgent = Truncate(userAgent, UserAgentMaxLength),
        };
    }

    private static bool IsHex64(string value)
    {
        foreach (var c in value)
        {
            if (c is (>= '0' and <= '9') or (>= 'a' and <= 'f'))
                continue;
            return false;
        }

        return true;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
