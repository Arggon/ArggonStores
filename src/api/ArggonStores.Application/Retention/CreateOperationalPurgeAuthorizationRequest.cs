using ArggonStores.Application.PlatformAdmin;

namespace ArggonStores.Application.Retention;

/// <summary>#1003b-auth — mint body. Reason is short non-PII (≤128) on the auth row.</summary>
public sealed class CreateOperationalPurgeAuthorizationRequest
{
    /// <summary>Required short non-PII justification/code (≤128).</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>Minted authorization + PlatformAudits id from the same transaction.</summary>
public sealed class OperationalPurgeAuthorizationDto
{
    public Guid Id { get; init; }
    public Guid StoreId { get; init; }
    public Guid ApprovedBy { get; init; }
    public DateTime ApprovedAt { get; init; }
    public DateTime ExpiresAt { get; init; }
    public Guid AuditId { get; init; }
}

public interface IOperationalPurgeAuthorizationService
{
    /// <summary>
    /// Mint a single-use authorization under <c>RunAs(storeId)</c> and write a PlatformAudits
    /// row in the same transaction (F20 / design-1093-h-handoff).
    /// </summary>
    /// <returns>Null when the store does not exist (404).</returns>
    Task<OperationalPurgeAuthorizationDto?> CreateAsync(
        Guid storeId,
        CreateOperationalPurgeAuthorizationRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);
}
