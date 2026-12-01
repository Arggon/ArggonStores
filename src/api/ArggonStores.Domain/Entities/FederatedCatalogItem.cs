namespace ArggonStores.Domain.Entities;

public class FederatedCatalogItem
{
    public FederatedCatalogItem()
    {
    }

    public FederatedCatalogItem(
        Guid id,
        Guid federatedStoreId,
        Guid externalProductId,
        string name,
        string? barcode,
        string unitType,
        decimal price,
        decimal stock,
        bool isActive,
        DateTime nowUtc)
    {
        Id = id;
        FederatedStoreId = federatedStoreId;
        ExternalProductId = externalProductId;
        Name = name;
        Barcode = barcode;
        UnitType = unitType;
        Price = price;
        Stock = stock;
        IsActive = isActive;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid FederatedStoreId { get; private set; }
    public Guid ExternalProductId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Barcode { get; private set; }
    public string UnitType { get; private set; } = "Unit";
    public decimal Price { get; private set; }
    public decimal Stock { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public FederatedStore FederatedStore { get; private set; } = null!;
}
