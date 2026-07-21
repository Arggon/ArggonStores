using ArggonStores.Shared;

namespace ArggonStores.Application.DTOs;

public class ProductCatalogDto
{
    public Guid Id { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string UnitType { get; set; } = string.Empty;
}
