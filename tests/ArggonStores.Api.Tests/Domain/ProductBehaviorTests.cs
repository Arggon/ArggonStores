using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class ProductBehaviorTests
{
    private static readonly DateTime FixedCreatedAt = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static Product CreateProduct(decimal taxRate)
    {
        return new Product(
            Guid.NewGuid(),
            "BARCODE-001",
            "Test Product",
            description: null,
            UnitType.Unit,
            taxRate,
            Guid.NewGuid(),
            FixedCreatedAt);
    }

    [Fact]
    public void Activate_SetsIsActive()
    {
        var product = new Product();
        product.Deactivate();

        product.Activate();

        Assert.True(product.IsActive);
    }

    [Fact]
    public void Deactivate_SetsInactive()
    {
        var product = new Product();

        product.Deactivate();

        Assert.False(product.IsActive);
    }

    // ── Tax-rate bounds are enforced at the entity (bug-tax-rate-bounds-bypassable-at-the-entity-layer) ──

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.01)]
    [InlineData(10)]
    public void Constructor_WithTaxRateOutsideFractionRange_ThrowsDomainValidationException(decimal taxRate)
    {
        var ex = Assert.Throws<DomainValidationException>(() => CreateProduct(taxRate));

        Assert.Equal("Tax rate must be a fraction between 0 and 1 (0.21 = 21%).", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.21)]
    [InlineData(1)]
    public void Constructor_WithTaxRateInsideFractionRange_SetsTaxRate(decimal taxRate)
    {
        var product = CreateProduct(taxRate);

        Assert.Equal(taxRate, product.TaxRate);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.01)]
    [InlineData(10)]
    public void Update_WithTaxRateOutsideFractionRange_ThrowsAndLeavesProductUnchanged(decimal taxRate)
    {
        var product = CreateProduct(0.21m);
        var createdAt = product.UpdatedAt;

        var ex = Assert.Throws<DomainValidationException>(
            () => product.Update("BARCODE-002", "Updated Name", "Updated description", UnitType.Weight, taxRate, Guid.NewGuid()));

        Assert.Equal("Tax rate must be a fraction between 0 and 1 (0.21 = 21%).", ex.Message);
        Assert.Equal(0.21m, product.TaxRate);
        Assert.Equal("BARCODE-001", product.Barcode);
        Assert.Equal("Test Product", product.Name);
        Assert.Equal(UnitType.Unit, product.UnitType);
        Assert.Equal(createdAt, product.UpdatedAt);
    }

    [Fact]
    public void Update_WithBoundaryTaxRateOne_SetsTaxRate()
    {
        var product = CreateProduct(0.21m);

        product.Update("BARCODE-002", "Updated Name", description: null, UnitType.Unit, 1m, product.CategoryId);

        Assert.Equal(1m, product.TaxRate);
    }
}
