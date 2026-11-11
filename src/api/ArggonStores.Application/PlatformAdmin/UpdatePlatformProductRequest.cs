namespace ArggonStores.Application.PlatformAdmin;

/// <summary>
/// #1093 S4 — Platform catalog master edit (no store price/stock). Reason is required for audit (F7).
/// </summary>
public sealed class UpdatePlatformProductRequest
{
    public string Barcode { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string UnitType { get; init; } = string.Empty;
    public decimal TaxRate { get; init; }
    public Guid CategoryId { get; init; }
    /// <summary>Required justification stored on the insert-only audit row (F7/F16).</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>Catalog-only response — Price is never set by PlatformAdmin (steward cannot touch store prices).</summary>
public sealed class PlatformProductDto
{
    public Guid Id { get; init; }
    public string Barcode { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string UnitType { get; init; } = string.Empty;
    public decimal TaxRate { get; init; }
    public Guid CategoryId { get; init; }
    public bool IsActive { get; init; }
    public DateTime UpdatedAt { get; init; }
    public Guid AuditId { get; init; }
}

/// <summary>Actor/auth context captured from the PlatformAdmin principal for the audit row.</summary>
public sealed class PlatformAuditActor
{
    public required string ActorOid { get; init; }
    public required string ActorTid { get; init; }
    public long? AuthTime { get; init; }
    public string? AmrSummary { get; init; }
    public string? AcrsSummary { get; init; }
    public Guid CorrelationId { get; init; }
}
