namespace ArggonStores.Application.DTOs;

public class StorefrontProductDto
{
    public Guid Id { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public decimal? BasePrice { get; set; }
    public decimal TaxRate { get; set; }
    public string UnitType { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public decimal AvailableStock { get; set; }
    public bool InStock { get; set; }
}
