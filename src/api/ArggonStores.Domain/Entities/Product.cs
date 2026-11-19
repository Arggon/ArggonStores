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
        // Tax rate is stored as a fraction of 1 (0.21 = 21%); the valid range is
        // owned by domain-entities-049 and enforced here so no caller can persist
        // an out-of-range rate, regardless of any service-layer validation.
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

    /// <summary>
    /// Who owns the catalog entry (issue #729). <see cref="OwnerType.Store"/> rows can
    /// only be edited or deleted by <see cref="OwnerStoreId"/>; <see cref="OwnerType.Platform"/>
    /// rows (shared by several stores) are read-only for every store.
    /// </summary>
    [JsonInclude]
    public OwnerType OwnerType { get; private set; } = OwnerType.Platform;

    /// <summary>Owning store; set exactly when <see cref="OwnerType"/> is <see cref="OwnerType.Store"/>.</summary>
    [JsonInclude]
    public Guid? OwnerStoreId { get; private set; }

    /// <summary>
    /// True when the product is perishable / not returnable (grocery default for fresh goods).
    /// Drives the buyer-facing "no arrepentimiento" exemption notice (Disp. 954/2025 art. 3.d,
    /// CCyC art. 1.116); it does not change any payment or order behavior on its own.
    /// </summary>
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
        // Guard before any mutation so a rejected update leaves the entity unchanged.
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

    /// <summary>
    /// Deny by default: only a Store-owned row owned by <paramref name="storeId"/> qualifies.
    /// Platform rows and any unknown owner type are denied to every store.
    /// Platform-owned catalog edits: see IPlatformCatalogService (#1093 S4).
    /// </summary>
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
