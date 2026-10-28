using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only click-wrap acceptance of the Merchant Agreement (Terms) or DPA annex (#1004).
/// Rows are never updated or deleted: no mutators, repository has no update/delete path, and
/// a database trigger rejects UPDATE and DELETE. Version strings are assigned by the server
/// from <see cref="Configuration.MerchantAgreementOptions"/>, never from the client.
/// </summary>
public sealed class MerchantAgreementAcceptance
{
    public const int DocumentVersionMaxLength = 64;
    public const int IpAddressMaxLength = 64;
    public const int UserAgentMaxLength = 512;

    private MerchantAgreementAcceptance()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid UserId { get; private set; }
    public MerchantAgreementDocumentType DocumentType { get; private set; }
    public string DocumentVersion { get; private set; } = string.Empty;
    public DateTime AcceptedAtUtc { get; private set; }

    /// <summary>Optional client IP (truncated). Audit-only; never used for auth.</summary>
    public string? IpAddress { get; private set; }

    /// <summary>Optional User-Agent (truncated). Audit-only.</summary>
    public string? UserAgent { get; private set; }

    public static MerchantAgreementAcceptance Create(
        Guid storeId,
        Guid userId,
        MerchantAgreementDocumentType documentType,
        string documentVersion,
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

        var version = documentVersion.Trim();
        if (version.Length > DocumentVersionMaxLength)
            throw new DomainValidationException($"Document version must be at most {DocumentVersionMaxLength} characters.");

        return new MerchantAgreementAcceptance
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            UserId = userId,
            DocumentType = documentType,
            DocumentVersion = version,
            AcceptedAtUtc = acceptedAtUtc,
            IpAddress = Truncate(ipAddress, IpAddressMaxLength),
            UserAgent = Truncate(userAgent, UserAgentMaxLength),
        };
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
