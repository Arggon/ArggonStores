namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Shared, stateless builders for tests over the legacy POS/inventory
/// <c>ProductDto</c> (ArggonStores.Shared.Products). Kept separate from
/// <see cref="StorefrontTestFixtures"/> (task-issue-36): the storefront DTO is a
/// different record family, and the two <c>MakeProduct</c> names must never
/// compete for the same using-static import.
/// Each call creates fresh instances; the caller owns the returned objects.
/// </summary>
public static class CatalogTestFixtures
{
    /// <summary>
    /// Consolidated ProductDto builder (was duplicated across ProductSearchTest,
    /// InventoryStockModalTest, InventoryPriceModalTest, PosQuickAddServiceTest,
    /// CartStateTest, ProductFormModalTest, InventoryPageTest and
    /// UnitProductModalTest). Defaults follow the most common family shape; files
    /// whose locals pinned other defaults either pass them explicitly per call or
    /// keep a one-line adapter (InventoryPageTest: CategoryId + IsActive;
    /// CartStateTest: IVA 21% default). Unset-optional fields (<paramref name="taxRate"/>)
    /// keep the DTO default so migrated builders stay byte-identical.
    /// </summary>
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
