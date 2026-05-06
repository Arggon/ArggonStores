namespace ArggonStores.Web.Models;

public class ProductDetailDto
{
    public string Id { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public decimal? BasePrice { get; set; }
    public string UnitType { get; set; } = "Unit";
    public decimal TaxRate { get; set; }
    public string CategoryId { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public bool IsActive { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}

public class CreateProductRequest
{
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string UnitType { get; set; } = "Unit";
    public decimal TaxRate { get; set; }
    public string CategoryId { get; set; } = string.Empty;
}

public class UpdateProductRequest
{
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string UnitType { get; set; } = "Unit";
    public decimal TaxRate { get; set; }
    public string CategoryId { get; set; } = string.Empty;
}

public class CategoryListDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ParentCategoryId { get; set; }
    public string? ParentName { get; set; }
    public int ProductCount { get; set; }
}

public class CreateCategoryRequest
{
    public string Name { get; set; } = string.Empty;
    public string? ParentCategoryId { get; set; }
}

public class UpdateCategoryRequest
{
    public string Name { get; set; } = string.Empty;
    public string? ParentCategoryId { get; set; }
}

public class InventoryDto
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal Stock { get; set; }
    public int MinStock { get; set; }
}

public class UpdateInventoryDto
{
    public decimal Stock { get; set; }
    public int MinStock { get; set; } = 10;
}

public class StoreProductPriceDto
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? BasePrice { get; set; }
    public string EffectiveFrom { get; set; } = string.Empty;
}

public class UpdateStoreProductPriceRequest
{
    public decimal Price { get; set; }
}

public class PriceHistoryDto
{
    public decimal Price { get; set; }
    public string EffectiveFrom { get; set; } = string.Empty;
    public string? EffectiveTo { get; set; }
}
