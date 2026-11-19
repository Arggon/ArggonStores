using ArggonStores.Shared.Products;

namespace ArggonStores.Shared.Inventory;

/// <summary>Inventory information for a single product.</summary>
public record InventoryDto
{
    /// <summary>Identifier of the product.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Display name of the product.</summary>
    public string ProductName { get; init; } = string.Empty;
    /// <summary>Current stock quantity.</summary>
    public decimal Stock { get; init; }
    /// <summary>Minimum stock level before a reorder is recommended.</summary>
    public int MinStock { get; init; }
    /// <summary>Date and time the inventory was last updated.</summary>
    public DateTime UpdatedAt { get; init; }
}

/// <summary>Payload for updating a product's inventory levels.</summary>
public record UpdateInventoryDto
{
    /// <summary>New stock quantity.</summary>
    public decimal Stock { get; init; }
    /// <summary>New minimum stock threshold.</summary>
    public int MinStock { get; init; }
}

/// <summary>Payload for creating a new product.</summary>
public record CreateProductRequest
{
    /// <summary>Product barcode (UPC/EAN/ISBN).</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Optional product description.</summary>
    public string? Description { get; init; }
    /// <summary>Selling price.</summary>
    public decimal Price { get; init; }
    /// <summary>Unit of measure (e.g. unit, kg, l).</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Tax rate (e.g. 0.21 for 21%).</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Identifier of the assigned category.</summary>
    public Guid CategoryId { get; init; }
    /// <summary>
    /// True when the product is perishable / not returnable (fresh goods). Drives the
    /// buyer-facing withdrawal-exemption notice (Disp. 954/2025 art. 3.d, CCyC art. 1.116);
    /// it does not change payment or order behavior on its own.
    /// </summary>
    public bool Perishable { get; init; }
    /// <summary>
    /// Ordered image set for the new product: entries with an <c>Id</c> keep an existing
    /// image (invalid on create), entries without one are new uploads. The first image is
    /// the primary one. Null/empty creates the product without images; a non-empty list
    /// must carry between 1 and <see cref="ProductImageRules.MaxImagesPerProduct"/> entries.
    /// </summary>
    public List<ProductImageInputDto>? Images { get; init; }
}

/// <summary>Payload for updating an existing product.</summary>
public record UpdateProductRequest
{
    /// <summary>Product barcode (UPC/EAN/ISBN).</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Optional product description.</summary>
    public string? Description { get; init; }
    /// <summary>Selling price.</summary>
    public decimal Price { get; init; }
    /// <summary>Unit of measure (e.g. unit, kg, l).</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Tax rate (e.g. 0.21 for 21%).</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Identifier of the assigned category.</summary>
    public Guid CategoryId { get; init; }
    /// <summary>True when the product is perishable / not returnable (see CreateProductRequest).</summary>
    public bool Perishable { get; init; }
    /// <summary>
    /// Ordered image set that replaces the product's images: entries with an <c>Id</c>
    /// keep that existing image, entries without one are new uploads. The first image is
    /// the primary one. Null leaves the current images untouched; an empty list removes
    /// them all; a non-empty list must carry between 1 and
    /// <see cref="ProductImageRules.MaxImagesPerProduct"/> entries.
    /// </summary>
    public List<ProductImageInputDto>? Images { get; init; }
}

/// <summary>Category information with product count for listing views.</summary>
public record CategoryListDto
{
    /// <summary>Unique identifier for the category.</summary>
    public Guid Id { get; init; }
    /// <summary>Category display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Identifier of the parent category, if any.</summary>
    public Guid? ParentCategoryId { get; init; }
    /// <summary>Name of the parent category, if any.</summary>
    public string? ParentName { get; init; }
    /// <summary>Number of products in this category.</summary>
    public int ProductCount { get; init; }
}

/// <summary>Payload for creating a new product category.</summary>
public record CreateCategoryRequest
{
    /// <summary>Category display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Identifier of the parent category, if any.</summary>
    public Guid? ParentCategoryId { get; init; }
}

/// <summary>Payload for updating an existing product category.</summary>
public record UpdateCategoryRequest
{
    /// <summary>Updated category display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Updated parent category identifier.</summary>
    public Guid? ParentCategoryId { get; init; }
}

/// <summary>Payload for updating a product's price in a specific store.</summary>
public record UpdateStoreProductPriceRequest
{
    /// <summary>New price value.</summary>
    public decimal Price { get; init; }
}

/// <summary>Record of a historical price change for a product.</summary>
public record PriceHistoryDto
{
    /// <summary>Unique identifier of the price change record.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the product whose price changed.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Identifier of the store where the price changed, if store-specific.</summary>
    public Guid? StoreId { get; init; }
    /// <summary>The price value at the time of the change.</summary>
    public decimal Price { get; init; }
    /// <summary>Date and time the price was changed.</summary>
    public DateTime ChangedAt { get; init; }
    /// <summary>Name of the user who changed the price.</summary>
    public string? ChangedByUserName { get; init; }
}

/// <summary>Store-specific price for a product, returned after updating the price.</summary>
public record StoreProductPriceDto
{
    /// <summary>Unique identifier of the price record.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the store where the price applies.</summary>
    public Guid StoreId { get; init; }
    /// <summary>Identifier of the product whose price was set.</summary>
    public Guid ProductId { get; init; }
    /// <summary>The new price value.</summary>
    public decimal Price { get; init; }
    /// <summary>Date and time the price was last updated.</summary>
    public DateTime UpdatedAt { get; init; }
}
