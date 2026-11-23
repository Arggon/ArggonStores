namespace ArggonStores.Application.PlatformAdmin;




public sealed class UpdatePlatformProductRequest
{
    public string Barcode { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string UnitType { get; init; } = string.Empty;
    public decimal TaxRate { get; init; }
    public Guid CategoryId { get; init; }

    public string Reason { get; init; } = string.Empty;
}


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


public sealed class PlatformAuditActor
{
    public required string ActorOid { get; init; }
    public required string ActorTid { get; init; }
    public long? AuthTime { get; init; }
    public string? AmrSummary { get; init; }
    public string? AcrsSummary { get; init; }
    public Guid CorrelationId { get; init; }
}
