using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Tenant-scoped transactional email send record (#1005b / Architect #1176 M3).
/// Stores only a masked recipient — never free-text body or raw email.
/// </summary>
public sealed class EmailSendRecord : ITenantScoped
{
    public const int IdempotencyKeyMaxLength = 128;
    public const int MessageTypeMaxLength = 64;
    public const int MaskedToMaxLength = 128;
    public const int StatusMaxLength = 32;
    public const int ProviderMessageIdMaxLength = 128;
    public const int ErrorCodeMaxLength = 64;

    public const string StatusSucceeded = "Succeeded";
    public const string StatusFailed = "Failed";
    public const string StatusUnknown = "Unknown";

    private EmailSendRecord()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string MessageType { get; private set; } = string.Empty;
    public string MaskedTo { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public string? ProviderMessageId { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static EmailSendRecord Create(
        Guid storeId,
        string idempotencyKey,
        string messageType,
        string maskedTo,
        string status,
        DateTime utcNow,
        string? providerMessageId = null,
        string? errorCode = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > IdempotencyKeyMaxLength)
            throw new DomainValidationException($"IdempotencyKey is required and must be ≤{IdempotencyKeyMaxLength}.");
        if (string.IsNullOrWhiteSpace(messageType) || messageType.Trim().Length > MessageTypeMaxLength)
            throw new DomainValidationException($"MessageType is required and must be ≤{MessageTypeMaxLength}.");
        if (string.IsNullOrWhiteSpace(maskedTo) || maskedTo.Trim().Length > MaskedToMaxLength)
            throw new DomainValidationException($"MaskedTo is required and must be ≤{MaskedToMaxLength}.");
        if (status is not (StatusSucceeded or StatusFailed or StatusUnknown))
            throw new DomainValidationException("Status must be Succeeded, Failed, or Unknown.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new EmailSendRecord
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            IdempotencyKey = idempotencyKey.Trim(),
            MessageType = messageType.Trim(),
            MaskedTo = maskedTo.Trim(),
            Status = status,
            ProviderMessageId = string.IsNullOrWhiteSpace(providerMessageId)
                ? null
                : providerMessageId.Trim()[..Math.Min(providerMessageId.Trim().Length, ProviderMessageIdMaxLength)],
            ErrorCode = string.IsNullOrWhiteSpace(errorCode)
                ? null
                : errorCode.Trim()[..Math.Min(errorCode.Trim().Length, ErrorCodeMaxLength)],
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void ApplyOutcome(string status, DateTime utcNow, string? providerMessageId = null, string? errorCode = null)
    {
        if (Status == StatusSucceeded)
            return;
        if (status is not (StatusSucceeded or StatusFailed or StatusUnknown))
            throw new DomainValidationException("Status must be Succeeded, Failed, or Unknown.");

        Status = status;
        if (!string.IsNullOrWhiteSpace(providerMessageId))
        {
            var trimmed = providerMessageId.Trim();
            ProviderMessageId = trimmed[..Math.Min(trimmed.Length, ProviderMessageIdMaxLength)];
        }
        if (!string.IsNullOrWhiteSpace(errorCode))
        {
            var trimmed = errorCode.Trim();
            ErrorCode = trimmed[..Math.Min(trimmed.Length, ErrorCodeMaxLength)];
        }
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
