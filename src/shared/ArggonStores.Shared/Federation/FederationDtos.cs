using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Shared.Federation;

public sealed record RegisterFederatedStoreRequest
{
    [Required]
    [MaxLength(200)]
    public string StoreName { get; init; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string Subdomain { get; init; } = string.Empty;

    [Required]
    [MaxLength(500)]
    public string PublicStorefrontUrl { get; init; } = string.Empty;

    [MaxLength(500)]
    public string Address { get; init; } = string.Empty;

    [MaxLength(50)]
    public string? Phone { get; init; }

    [MaxLength(255)]
    public string? Email { get; init; }

    [MaxLength(20)]
    public string Cuit { get; init; } = string.Empty;

    [MaxLength(200)]
    public string? Hours { get; init; }

    [MaxLength(500)]
    public string? LogoUrl { get; init; }

    public double? Latitude { get; init; }

    public double? Longitude { get; init; }
}

public sealed record RegisterFederatedStoreResponse
{
    public Guid InstanceId { get; init; }
    public string ApiKey { get; init; } = string.Empty;
    public DateTime RegisteredAtUtc { get; init; }
}

public sealed record FederatedCatalogItemDto
{
    public Guid ExternalProductId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public string UnitType { get; init; } = "Unit";
    public decimal Price { get; init; }
    public decimal Stock { get; init; }
    public bool IsActive { get; init; } = true;
}

public static class FederatedCatalogSync
{
    public const int SchemaVersion = 1;

    public const string ProductsSection = "products";
}

public sealed record SyncFederatedCatalogRequest
{
    public int SchemaVersion { get; init; } = 1;

    public string? StoreName { get; init; }
    public string? Address { get; init; }
    public string? PublicStorefrontUrl { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    [MaxLength(20)]
    public string? Cuit { get; init; }
    public List<FederatedCatalogItemDto> Items { get; init; } = [];
}

public sealed record SyncFederatedCatalogResponse
{
    public int SyncedCount { get; init; }
    public DateTime ReceivedAtUtc { get; init; }
    public IReadOnlyList<string>? StoredSections { get; init; }
}

public sealed record MasterCatalogItemDto
{
    public Guid ProductId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public string UnitType { get; init; } = "Unit";
    public List<string> ImageUrls { get; init; } = [];
}

public sealed record FederationStatusDto
{
    public bool IsSelfHosted { get; init; }
    public bool Enabled { get; init; }
    public string CloudEndpoint { get; init; } = string.Empty;
    public string? PublicStorefrontUrl { get; init; }
    public Guid? InstanceId { get; init; }
    public bool IsRegistered { get; init; }
    public DateTime? LastSyncedAtUtc { get; init; }
    public string? LastError { get; init; }
    public IReadOnlyList<string> MissingSellerData { get; init; } = [];
}

public sealed record TriggerFederationSyncRequest
{
    public string? PublicStorefrontUrl { get; init; }
}
