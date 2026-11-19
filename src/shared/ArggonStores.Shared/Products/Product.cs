namespace ArggonStores.Shared.Products;

/// <summary>Basic product category information.</summary>
public record CategoryDto
{
    /// <summary>Category display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Name of the parent category, if any.</summary>
    public string? ParentName { get; init; }
}

/// <summary>Standard product information returned in list and search results.</summary>
public record ProductDto
{
    /// <summary>Unique identifier for the product.</summary>
    public Guid Id { get; init; }
    /// <summary>Product barcode (UPC/EAN/ISBN).</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Optional product description.</summary>
    public string? Description { get; init; }
    /// <summary>Current selling price.</summary>
    public decimal Price { get; init; }
    /// <summary>Unit of measure for the product (e.g. unit, kg, l).</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Tax rate applied to the product (e.g. 0.21 for 21%).</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Identifier of the assigned category.</summary>
    public Guid CategoryId { get; init; }
    /// <summary>Whether the product is currently active and available for sale.</summary>
    public bool IsActive { get; init; }
    /// <summary>True when the product is perishable / not returnable (buyer-facing exemption notice).</summary>
    public bool Perishable { get; init; }
    /// <summary>Category details, if included.</summary>
    public CategoryDto? Category { get; init; }
    /// <summary>Current stock quantity across the store.</summary>
    public decimal Stock { get; init; }
    /// <summary>Minimum stock level before a reorder is recommended.</summary>
    public int MinStock { get; init; }
    /// <summary>Date and time the product was created.</summary>
    public DateTime CreatedAt { get; init; }
    /// <summary>Date and time the product was last updated.</summary>
    public DateTime UpdatedAt { get; init; }
    /// <summary>
    /// Product images in carousel order; the first one is the primary image.
    /// Empty when the product has no images.
    /// </summary>
    public IReadOnlyList<ProductImageDto> Images { get; init; } = [];
}

/// <summary>Detailed product information including category name.</summary>
public record ProductDetailDto
{
    /// <summary>Unique identifier for the product.</summary>
    public Guid Id { get; init; }
    /// <summary>Product barcode (UPC/EAN/ISBN).</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Optional product description.</summary>
    public string? Description { get; init; }
    /// <summary>Current selling price.</summary>
    public decimal Price { get; init; }
    /// <summary>Unit of measure for the product (e.g. unit, kg, l).</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Tax rate applied to the product (e.g. 0.21 for 21%).</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Identifier of the assigned category.</summary>
    public Guid CategoryId { get; init; }
    /// <summary>Whether the product is currently active and available for sale.</summary>
    public bool IsActive { get; init; }
    /// <summary>Date and time the product was created.</summary>
    public DateTime CreatedAt { get; init; }
    /// <summary>Date and time the product was last updated.</summary>
    public DateTime UpdatedAt { get; init; }
    /// <summary>Display name of the assigned category.</summary>
    public string? CategoryName { get; init; }
    /// <summary>Category details, if included.</summary>
    public CategoryDto? Category { get; init; }
    /// <summary>
    /// Product images in carousel order; the first one is the primary image.
    /// Empty when the product has no images.
    /// </summary>
    public IReadOnlyList<ProductImageDto> Images { get; init; } = [];
}

/// <summary>Lightweight product summary returned by the global catalog picker.</summary>
public record ProductCatalogDto
{
    /// <summary>Unique identifier for the product.</summary>
    public Guid Id { get; init; }
    /// <summary>Product barcode (UPC/EAN/ISBN).</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Unit of measure for the product (e.g. unit, kg, l).</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Category details, if included.</summary>
    public CategoryDto? Category { get; init; }
}

/// <summary>Generic paginated response wrapper.</summary>
public record PaginatedResponse<T>
{
    /// <summary>Items on the current page.</summary>
    public IReadOnlyList<T> Items { get; init; } = [];
    /// <summary>Current page number (1-based).</summary>
    public int Page { get; init; }
    /// <summary>Maximum number of items per page.</summary>
    public int PageSize { get; init; }
    /// <summary>Total number of items across all pages.</summary>
    public int TotalCount { get; init; }
    /// <summary>Total number of pages.</summary>
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
}
