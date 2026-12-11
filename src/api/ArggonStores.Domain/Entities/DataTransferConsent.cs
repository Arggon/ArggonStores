using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public sealed class DataTransferConsent
{
    public const int ProviderMaxLength = 200;
    public const int CountryMaxLength = 100;
    public const int TextVersionMaxLength = 64;
    public const int LocaleMaxLength = MerchantAgreementDocument.LocaleMaxLength;
    public const int Sha256HexLength = MerchantAgreementDocument.Sha256HexLength;
    public const int IpAddressMaxLength = MerchantAgreementAcceptance.IpAddressMaxLength;
    public const int UserAgentMaxLength = MerchantAgreementAcceptance.UserAgentMaxLength;

    private DataTransferConsent()
    {
    }

    public Guid Id { get; private set; }
    public DataTransferConsentSubjectKind SubjectKind { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Guid? OrderId { get; private set; }
    public Guid? StoreId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string Country { get; private set; } = string.Empty;
    public string TextVersion { get; private set; } = string.Empty;
    public string TextSha256 { get; private set; } = string.Empty;
    public string Locale { get; private set; } = string.Empty;
    public DateTime ConsentedAtUtc { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }

    public static DataTransferConsent ForCustomer(
        Guid customerId,
        string provider,
        string country,
        string textVersion,
        string textSha256,
        string locale,
        DateTime consentedAtUtc,
        string? ipAddress = null,
        string? userAgent = null)
    {
        if (customerId == Guid.Empty)
            throw new DomainValidationException("Customer id is required.");
        return Create(DataTransferConsentSubjectKind.Customer, customerId, null, null, provider, country, textVersion,
            textSha256, locale, consentedAtUtc, ipAddress, userAgent);
    }

    public static DataTransferConsent ForOrder(
        Guid orderId,
        Guid storeId,
        Guid? customerId,
        string provider,
        string country,
        string textVersion,
        string textSha256,
        string locale,
        DateTime consentedAtUtc,
        string? ipAddress = null,
        string? userAgent = null)
    {
        if (orderId == Guid.Empty)
            throw new DomainValidationException("Order id is required.");
        if (storeId == Guid.Empty)
            throw new DomainValidationException("Store id is required.");
        return Create(DataTransferConsentSubjectKind.Order, customerId, orderId, storeId, provider, country, textVersion,
            textSha256, locale, consentedAtUtc, ipAddress, userAgent);
    }

    public static DataTransferConsent ForStore(
        Guid storeId,
        string provider,
        string country,
        string textVersion,
        string textSha256,
        string locale,
        DateTime consentedAtUtc,
        string? ipAddress = null,
        string? userAgent = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("Store id is required.");
        return Create(DataTransferConsentSubjectKind.Store, null, null, storeId, provider, country, textVersion,
            textSha256, locale, consentedAtUtc, ipAddress, userAgent);
    }

    private static DataTransferConsent Create(
        DataTransferConsentSubjectKind subjectKind,
        Guid? customerId,
        Guid? orderId,
        Guid? storeId,
        string provider,
        string country,
        string textVersion,
        string textSha256,
        string locale,
        DateTime consentedAtUtc,
        string? ipAddress,
        string? userAgent)
    {
        if (!Enum.IsDefined(subjectKind) || subjectKind == 0)
            throw new DomainValidationException("Consent subject kind is invalid.");
        if (customerId == Guid.Empty || orderId == Guid.Empty)
            throw new DomainValidationException("Consent subject ids must not be empty.");

        var sha = textSha256.Trim().ToLowerInvariant();
        if (sha.Length != Sha256HexLength || !IsHex64(sha))
            throw new DomainValidationException("Consent text SHA-256 must be a 64-char lowercase hex digest.");

        return new DataTransferConsent
        {
            Id = Guid.NewGuid(),
            SubjectKind = subjectKind,
            CustomerId = customerId,
            OrderId = orderId,
            StoreId = storeId,
            Provider = Require(provider, "Provider", ProviderMaxLength),
            Country = Require(country, "Country", CountryMaxLength),
            TextVersion = Require(textVersion, "Consent text version", TextVersionMaxLength),
            TextSha256 = sha,
            Locale = Require(locale, "Locale", LocaleMaxLength),
            ConsentedAtUtc = consentedAtUtc,
            IpAddress = Truncate(ipAddress, IpAddressMaxLength),
            UserAgent = Truncate(userAgent, UserAgentMaxLength),
        };
    }

    private static string Require(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainValidationException($"{name} is required.");
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new DomainValidationException($"{name} must be at most {maxLength} characters.");
        return trimmed;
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
