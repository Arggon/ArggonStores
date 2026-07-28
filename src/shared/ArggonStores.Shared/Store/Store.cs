namespace ArggonStores.Shared.Store;

/// <summary>Full store information used in administrative contexts.
/// Includes administrative fields (IsActive, timestamps) not exposed in <see cref="PublicStoreDto"/>.
/// These two types share the same base fields; keep them in sync when adding properties.</summary>
public record StoreDto
{
    /// <summary>Unique identifier for the store.</summary>
    public Guid Id { get; init; }
    /// <summary>Store display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Physical street address of the store.</summary>
    public string Address { get; init; } = string.Empty;
    /// <summary>Contact phone number.</summary>
    public string? Phone { get; init; }
    /// <summary>Contact email address.</summary>
    public string? Email { get; init; }
    /// <summary>Store operating hours description.</summary>
    public string? Hours { get; init; }
    /// <summary>URL of the store's logo image.</summary>
    public string? LogoUrl { get; init; }
    /// <summary>Geographic latitude for mapping.</summary>
    public double? Latitude { get; init; }
    /// <summary>Geographic longitude for mapping.</summary>
    public double? Longitude { get; init; }
    /// <summary>Unique subdomain for the store's storefront.</summary>
    public string Subdomain { get; init; } = string.Empty;
    /// <summary>Whether the store is currently active.</summary>
    public bool IsActive { get; init; }
    /// <summary>Date and time the store was created.</summary>
    public DateTime CreatedAt { get; init; }
    /// <summary>Date and time the store was last updated.</summary>
    public DateTime UpdatedAt { get; init; }
}

/// <summary>Compact store summary for list views.</summary>
public record StoreSummaryDto
{
    /// <summary>Unique identifier for the store.</summary>
    public Guid Id { get; init; }
    /// <summary>Store display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>URL of the store's logo image.</summary>
    public string? LogoUrl { get; init; }
    /// <summary>Physical street address of the store.</summary>
    public string? Address { get; init; }
    /// <summary>Unique subdomain for the store's storefront.</summary>
    public string Subdomain { get; init; } = string.Empty;
    /// <summary>Whether the store is currently active.</summary>
    public bool IsActive { get; init; }
}

/// <summary>Public-facing store information for storefront display.
/// Subset of <see cref="StoreDto"/> without administrative fields (IsActive, CreatedAt, UpdatedAt).
/// These two types share the same base fields; keep them in sync when adding properties.</summary>
public record PublicStoreDto
{
    /// <summary>Unique identifier for the store.</summary>
    public Guid Id { get; init; }
    /// <summary>Store display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Physical street address of the store.</summary>
    public string Address { get; init; } = string.Empty;
    /// <summary>Contact phone number.</summary>
    public string? Phone { get; init; }
    /// <summary>Contact email address.</summary>
    public string? Email { get; init; }
    /// <summary>Store operating hours description.</summary>
    public string? Hours { get; init; }
    /// <summary>URL of the store's logo image.</summary>
    public string? LogoUrl { get; init; }
    /// <summary>Geographic latitude for mapping.</summary>
    public double? Latitude { get; init; }
    /// <summary>Geographic longitude for mapping.</summary>
    public double? Longitude { get; init; }
    /// <summary>Unique subdomain for the store's storefront.</summary>
    public string Subdomain { get; init; } = string.Empty;
}

/// <summary>Payload for creating a new store.</summary>
public record CreateStoreDto
{
    /// <summary>Store display name.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Physical street address of the store.</summary>
    public string Address { get; set; } = string.Empty;
    /// <summary>Contact phone number.</summary>
    public string? Phone { get; set; }
    /// <summary>Contact email address.</summary>
    public string? Email { get; set; }
    /// <summary>Store operating hours description.</summary>
    public string? Hours { get; set; }
    /// <summary>URL of the store's logo image.</summary>
    public string? LogoUrl { get; set; }
    /// <summary>Geographic latitude for mapping.</summary>
    public double? Latitude { get; set; }
    /// <summary>Geographic longitude for mapping.</summary>
    public double? Longitude { get; set; }
    /// <summary>Unique subdomain for the store's storefront.</summary>
    public string Subdomain { get; set; } = string.Empty;
    /// <summary>Username for the initial store owner account.</summary>
    public string? OwnerUsername { get; set; }
    /// <summary>Password for the initial store owner account.</summary>
    public string? OwnerPassword { get; set; }
}

/// <summary>Payload for updating an existing store.</summary>
public record UpdateStoreDto
{
    /// <summary>Updated store display name.</summary>
    public string? Name { get; set; }
    /// <summary>Updated physical street address.</summary>
    public string? Address { get; set; }
    /// <summary>Updated contact phone number.</summary>
    public string? Phone { get; set; }
    /// <summary>Updated contact email address.</summary>
    public string? Email { get; set; }
    /// <summary>Updated operating hours description.</summary>
    public string? Hours { get; set; }
    /// <summary>Updated logo image URL.</summary>
    public string? LogoUrl { get; set; }
    /// <summary>Updated geographic latitude.</summary>
    public double? Latitude { get; set; }
    /// <summary>Updated geographic longitude.</summary>
    public double? Longitude { get; set; }
    /// <summary>Updated subdomain.</summary>
    public string? Subdomain { get; set; }
    /// <summary>Whether the store is active.</summary>
    public bool? IsActive { get; set; }
}

/// <summary>Response returned after registering a new store with its owner.</summary>
public record RegisterStoreResponseDto
{
    /// <summary>Identifier of the created store.</summary>
    public Guid StoreId { get; init; }
    /// <summary>Identifier of the created owner user.</summary>
    public Guid UserId { get; init; }
}

/// <summary>Product search result with store availability information.</summary>
public record SearchResult
{
    /// <summary>Identifier of the matching product.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Display name of the matching product.</summary>
    public string ProductName { get; init; } = string.Empty;
    /// <summary>Product barcode, if available.</summary>
    public string? Barcode { get; init; }
    /// <summary>Default selling price.</summary>
    public decimal Price { get; init; }
    /// <summary>Unit of measure for the product.</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>List of stores where the product is available.</summary>
    public List<StoreProductResult> Stores { get; init; } = [];
}

/// <summary>Store availability and pricing for a specific product.</summary>
public record StoreProductResult
{
    /// <summary>Identifier of the store.</summary>
    public Guid StoreId { get; init; }
    /// <summary>Display name of the store.</summary>
    public string StoreName { get; init; } = string.Empty;
    /// <summary>Store subdomain for linking.</summary>
    public string Subdomain { get; init; } = string.Empty;
    /// <summary>Current stock quantity at this store.</summary>
    public decimal Stock { get; init; }
    /// <summary>Price at this store.</summary>
    public decimal Price { get; init; }
    /// <summary>Distance from the search location, in kilometers.</summary>
    public double? Distance { get; init; }
}
