using System.Text.Json.Serialization;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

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
        bool isActive = true,
        bool perishable = false)
    {



        ValidateTaxRate(taxRate);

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
        Perishable = perishable;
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
    public OwnerType OwnerType { get; private set; } = OwnerType.Platform;


    [JsonInclude]
    public Guid? OwnerStoreId { get; private set; }






    [JsonInclude]
    public bool Perishable { get; private set; }

    [JsonInclude]
    public DateTime CreatedAt { get; private set; }

    [JsonInclude]
    public DateTime UpdatedAt { get; private set; }

    public Category? Category { get; set; }
    public ICollection<StockMovement> StockMovements { get; set; } = [];
    public ICollection<StoreProduct> StoreProducts { get; set; } = [];

    public void Update(string barcode, string name, string? description, UnitType unitType, decimal taxRate, Guid categoryId, bool perishable = false)
    {

        ValidateTaxRate(taxRate);

        Barcode = barcode;
        Name = name;
        Description = description;
        UnitType = unitType;
        TaxRate = taxRate;
        CategoryId = categoryId;
        Perishable = perishable;
        UpdatedAt = DateTime.UtcNow;
    }

    public void AssignOwner(Guid storeId)
    {
        OwnerType = OwnerType.Store;
        OwnerStoreId = storeId;
    }






    public bool IsOwnedBy(Guid storeId) => OwnerType == OwnerType.Store && OwnerStoreId == storeId;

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

    private static void ValidateTaxRate(decimal taxRate)
    {
        if (taxRate is < 0m or > 1m)
        {
            throw new DomainValidationException("Tax rate must be a fraction between 0 and 1 (0.21 = 21%).");
        }
    }
}
