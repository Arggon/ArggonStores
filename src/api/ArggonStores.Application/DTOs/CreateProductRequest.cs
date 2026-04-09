using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.DTOs;

public class CreateProductRequest
{
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public UnitType UnitType { get; set; }
    public decimal TaxRate { get; set; }
    public Guid CategoryId { get; set; }
    public int Stock { get; set; }
}
