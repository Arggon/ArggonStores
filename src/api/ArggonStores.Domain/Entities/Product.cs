using System.Text.Json.Serialization;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class Product
{
    public Product()
    {
    }

    public Product(
        Guid id,
        string barcode,
        string name,
        string? description,
        UnitType unitType,
        decimal taxRate,
        Guid categoryId,
        DateTime createdAt,
        bool isActive = true)
    {
        Id = id;
        Barcode = barcode;
        Name = name;
        Description = description;
        UnitType = unitType;
        TaxRate = taxRate;
        CategoryId = categoryId;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        IsActive = isActive;
    }

    [JsonInclude]
    public Guid Id { get; private set; }

    [JsonInclude]
    public string Barcode { get; private set; } = string.Empty;

    [JsonInclude]
    public string Name { get; private set; } = string.Empty;

    [JsonInclude]
    public string? Description { get; private set; }

    [JsonInclude]
    public UnitType UnitType { get; private set; }

    [JsonInclude]
    public decimal TaxRate { get; private set; }

    [JsonInclude]
    public Guid CategoryId { get; private set; }

    [JsonInclude]
    public bool IsActive { get; private set; }

    [JsonInclude]
    public DateTime CreatedAt { get; private set; }

    [JsonInclude]
    public DateTime UpdatedAt { get; private set; }

    public Category? Category { get; set; }
    public ICollection<StockMovement> StockMovements { get; set; } = [];
    public ICollection<StoreProduct> StoreProducts { get; set; } = [];

    public void Update(string barcode, string name, string? description, UnitType unitType, decimal taxRate, Guid categoryId)
    {
        Barcode = barcode;
        Name = name;
        Description = description;
        UnitType = unitType;
        TaxRate = taxRate;
        CategoryId = categoryId;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ChangeCategory(Guid categoryId)
    {
        CategoryId = categoryId;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Activate()
    {
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }
}
