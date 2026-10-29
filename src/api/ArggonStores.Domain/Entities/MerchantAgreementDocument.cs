using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using System.Security.Cryptography;
using System.Text;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Immutable published snapshot of a Merchant Agreement or DPA text (#1004 Legal).
/// Append-only: one row per (DocumentType, Version, Locale). Acceptance rows copy
/// <see cref="Sha256"/> so evidence proves which exact UTF-8 text was shown.
/// </summary>
public sealed class MerchantAgreementDocument
{
    public const int VersionMaxLength = 64;
    public const int LocaleMaxLength = 16;
    public const int Sha256HexLength = 64;
    public const string LocaleEsAr = "es-AR";
    public const string LocaleEn = "en";

    private MerchantAgreementDocument()
    {
    }

    public Guid Id { get; private set; }
    public MerchantAgreementDocumentType DocumentType { get; private set; }
    public string Version { get; private set; } = string.Empty;
    public string Locale { get; private set; } = string.Empty;
    /// <summary>Lowercase hex SHA-256 of <see cref="BodyText"/> encoded as UTF-8 (no BOM, LF newlines).</summary>
    public string Sha256 { get; private set; } = string.Empty;
    public string BodyText { get; private set; } = string.Empty;
    public DateTime PublishedAtUtc { get; private set; }

    public static MerchantAgreementDocument Create(
        MerchantAgreementDocumentType documentType,
        string version,
        string locale,
        string bodyText,
        DateTime publishedAtUtc)
    {
        if (documentType is not (MerchantAgreementDocumentType.Terms or MerchantAgreementDocumentType.Dpa))
            throw new DomainValidationException("Document type is invalid.");
        if (string.IsNullOrWhiteSpace(version))
            throw new DomainValidationException("Document version is required.");
        if (string.IsNullOrWhiteSpace(locale))
            throw new DomainValidationException("Locale is required.");
        if (string.IsNullOrEmpty(bodyText))
            throw new DomainValidationException("Body text is required.");

        var ver = version.Trim();
        if (ver.Length > VersionMaxLength)
            throw new DomainValidationException($"Version must be at most {VersionMaxLength} characters.");

        var loc = NormalizeLocale(locale);
        var sha = ComputeSha256Hex(bodyText);

        return new MerchantAgreementDocument
        {
            Id = Guid.NewGuid(),
            DocumentType = documentType,
            Version = ver,
            Locale = loc,
            Sha256 = sha,
            BodyText = bodyText,
            PublishedAtUtc = publishedAtUtc,
        };
    }

    public static string NormalizeLocale(string locale)
    {
        var loc = locale.Trim();
        if (loc.Equals("es-AR", StringComparison.OrdinalIgnoreCase) || loc.Equals("es_AR", StringComparison.OrdinalIgnoreCase))
            return LocaleEsAr;
        if (loc.Equals("en", StringComparison.OrdinalIgnoreCase) || loc.Equals("en-US", StringComparison.OrdinalIgnoreCase))
            return LocaleEn;
        throw new DomainValidationException("Locale must be es-AR or en.");
    }

    public static string ComputeSha256Hex(string bodyText)
    {
        ArgumentNullException.ThrowIfNull(bodyText);
        return ComputeSha256Hex(Encoding.UTF8.GetBytes(bodyText));
    }

    /// <summary>Lowercase hex SHA-256 of the exact UTF-8 bytes (no normalization).</summary>
    public static string ComputeSha256Hex(ReadOnlySpan<byte> utf8Body)
    {
        var hash = SHA256.HashData(utf8Body);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
