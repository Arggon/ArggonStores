namespace ArggonStores.Web.Tests.Common;









public static class CatalogTestFixtures
{










    public static ProductDto MakeProduct(
        Guid? id = null,
        string name = "Test Product",
        decimal price = 10m,
        decimal stock = 50m,
        string unitType = "Unit",
        int minStock = 5,
        decimal? taxRate = null,
        bool isActive = false,
        Guid categoryId = default,
        string? barcode = "123456")
    {
        return new ProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = barcode ?? string.Empty,
            UnitType = unitType,
            Price = price,
            Stock = stock,
            MinStock = minStock,
            TaxRate = taxRate ?? 0m,
            IsActive = isActive,
            CategoryId = categoryId,
        };
    }
}
