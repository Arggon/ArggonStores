using ArggonStores.Shared.Products;

namespace ArggonStores.Shared.Inventory;


public record InventoryDto
{

    public Guid ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public decimal Stock { get; init; }

    public int MinStock { get; init; }

    public DateTime UpdatedAt { get; init; }
}


public record UpdateInventoryDto
{

    public decimal Stock { get; init; }

    public int MinStock { get; init; }
}


public record CreateProductRequest
{

    public string Barcode { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public decimal Price { get; init; }

    public string UnitType { get; init; } = string.Empty;

    public decimal TaxRate { get; init; }

    public Guid CategoryId { get; init; }





    public bool Perishable { get; init; }






    public List<ProductImageInputDto>? Images { get; init; }
}


public record UpdateProductRequest
{

    public string Barcode { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public decimal Price { get; init; }

    public string UnitType { get; init; } = string.Empty;

    public decimal TaxRate { get; init; }

    public Guid CategoryId { get; init; }

    public bool Perishable { get; init; }







    public List<ProductImageInputDto>? Images { get; init; }
}


public record CategoryListDto
{

    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public Guid? ParentCategoryId { get; init; }

    public string? ParentName { get; init; }

    public int ProductCount { get; init; }
}


public record CreateCategoryRequest
{

    public string Name { get; init; } = string.Empty;

    public Guid? ParentCategoryId { get; init; }
}


public record UpdateCategoryRequest
{

    public string Name { get; init; } = string.Empty;

    public Guid? ParentCategoryId { get; init; }
}


public record UpdateStoreProductPriceRequest
{

    public decimal Price { get; init; }
}


public record PriceHistoryDto
{

    public Guid Id { get; init; }

    public Guid ProductId { get; init; }

    public Guid? StoreId { get; init; }

    public decimal Price { get; init; }

    public DateTime ChangedAt { get; init; }

    public string? ChangedByUserName { get; init; }
}


public record StoreProductPriceDto
{

    public Guid Id { get; init; }

    public Guid StoreId { get; init; }

    public Guid ProductId { get; init; }

    public decimal Price { get; init; }

    public DateTime UpdatedAt { get; init; }
}
