namespace ArggonStores.Application.DTOs;

public class ProductDto
{
    public Guid Id { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public decimal? BasePrice { get; set; }
    public string UnitType { get; set; } = string.Empty;
    public decimal TaxRate { get; set; }
    public Guid CategoryId { get; set; }
    public bool IsActive { get; set; }
    public CategoryDto? Category { get; set; }
    public decimal Stock { get; set; }
    public int MinStock { get; set; }
}

public class ProductCatalogDto
{
    public Guid Id { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string UnitType { get; set; } = string.Empty;
}
