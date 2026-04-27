using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class Product
{
    public Guid Id { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public UnitType UnitType { get; set; }
    public decimal TaxRate { get; set; }
    public Guid CategoryId { get; set; }
    public int MinStock { get; set; } = 10;
    public decimal Stock { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // Navigation property
    public Category? Category { get; set; }
    public ICollection<StockMovement> StockMovements { get; set; } = [];
    public ICollection<StoreProduct> StoreProducts { get; set; } = [];
}
