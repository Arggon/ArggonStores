using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Per-run destructive-purge authorization (#1003b / Security P2-1).
/// Config never arms deletes — only an unexpired, unconsumed row does.
/// </summary>
/// <remarks>
/// Minted by the PlatformAdmin + <c>RequireRecentStepUp</c> endpoint (#1003b-auth / F20):
/// single-use, <see cref="ExpiresAt"/> = ApprovedAt + 24h, Reason ≤128 non-PII.
/// </remarks>
public sealed class OperationalPurgeAuthorization : ITenantScoped
{
    public const int DefaultValidityHours = 24;

    private OperationalPurgeAuthorization()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    /// <summary>Platform-admin subject id — never email.</summary>
    public Guid ApprovedBy { get; private set; }
    public DateTime ApprovedAt { get; private set; }
    /// <summary>Always ApprovedAt + <see cref="DefaultValidityHours"/> (decision A).</summary>
    public DateTime ExpiresAt { get; private set; }
    /// <summary>Short non-PII reason code/text (≤128).</summary>
    public string Reason { get; private set; } = string.Empty;
    public DateTime? ConsumedAt { get; private set; }
    /// <summary>Correlation / run id of the consuming purge.</summary>
    public Guid? RunId { get; private set; }

    public bool IsAvailable(DateTime nowUtc) =>
        ConsumedAt is null && ExpiresAt > DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);

    /// <summary>
    /// #1003b-auth / F20 factory. ExpiresAt = ApprovedAt + 24h. Reason required, ≤128, non-PII.
    /// </summary>
    public static OperationalPurgeAuthorization Create(
        Guid storeId,
        Guid approvedBy,
        DateTime approvedAtUtc,
        string reason)
    {
        if (storeId == Guid.Empty || approvedBy == Guid.Empty)
            throw new DomainValidationException("StoreId and ApprovedBy are required.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 128)
            throw new DomainValidationException("Reason is required and must be ≤128 chars.");
        var approved = DateTime.SpecifyKind(approvedAtUtc, DateTimeKind.Utc);
        var expires = approved.AddHours(DefaultValidityHours);

        return new OperationalPurgeAuthorization
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            ApprovedBy = approvedBy,
            ApprovedAt = approved,
            ExpiresAt = expires,
            Reason = reason.Trim(),
        };
    }

    /// <summary>Alias for tests that predate the production <see cref="Create"/> name.</summary>
    public static OperationalPurgeAuthorization CreateForTestsOrOutOfBand(
        Guid storeId,
        Guid approvedBy,
        DateTime approvedAtUtc,
        string reason) =>
        Create(storeId, approvedBy, approvedAtUtc, reason);

    public void Consume(Guid runId, DateTime nowUtc)
    {
        if (ConsumedAt is not null)
            throw new DomainValidationException("Authorization already consumed.");
        if (ExpiresAt <= DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc))
            throw new DomainValidationException("Authorization expired.");
        if (runId == Guid.Empty)
            throw new DomainValidationException("RunId is required.");
        ConsumedAt = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        RunId = runId;
    }
}
