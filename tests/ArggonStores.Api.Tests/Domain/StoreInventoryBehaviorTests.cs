using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class StoreInventoryBehaviorTests
{
    [Fact]
    public void DeductStock_WithinStock_ReducesStock()
    {
        var inventory = new StoreInventory(10m);

        inventory.DeductStock(3m);

        Assert.Equal(7m, inventory.Stock);
    }

    [Fact]
    public void DeductStock_ExactlyAvailableStock_LeavesZero()
    {
        var inventory = new StoreInventory(5m);

        inventory.DeductStock(5m);

        Assert.Equal(0m, inventory.Stock);
    }

    [Fact]
    public void DeductStock_BeyondStock_ThrowsAndStockUnchanged()
    {
        var inventory = new StoreInventory(10m);

        var ex = Assert.Throws<DomainValidationException>(() => inventory.DeductStock(11m));

        Assert.Equal("Insufficient stock.", ex.Message);
        Assert.Equal(10m, inventory.Stock);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DeductStock_NonPositiveQuantity_Throws(decimal quantity)
    {
        var inventory = new StoreInventory(10m);

        var ex = Assert.Throws<DomainValidationException>(() => inventory.DeductStock(quantity));

        Assert.Equal("Quantity must be greater than zero.", ex.Message);
        Assert.Equal(10m, inventory.Stock);
    }

    [Fact]
    public void RestoreStock_IncreasesStock()
    {
        var inventory = new StoreInventory(10m);

        inventory.RestoreStock(5m);

        Assert.Equal(15m, inventory.Stock);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void RestoreStock_NonPositiveQuantity_Throws(decimal quantity)
    {
        var inventory = new StoreInventory(10m);

        var ex = Assert.Throws<DomainValidationException>(() => inventory.RestoreStock(quantity));

        Assert.Equal("Quantity must be greater than zero.", ex.Message);
        Assert.Equal(10m, inventory.Stock);
    }

    [Fact]
    public void DeductStock_UpdatesUpdatedAt()
    {
        var inventory = new StoreInventory(10m);

        inventory.DeductStock(1m);

        Assert.NotEqual(default, inventory.UpdatedAt);
    }

    [Fact]
    public void SetStock_NegativeStock_ThrowsAndValuesUnchanged()
    {
        var inventory = new StoreInventory(10m);

        var ex = Assert.Throws<DomainValidationException>(() => inventory.SetStock(-1m, 10));

        Assert.Equal("Stock cannot be negative.", ex.Message);
        Assert.Equal(10m, inventory.Stock);
        Assert.Equal(10, inventory.MinStock);
    }

    [Fact]
    public void SetStock_NegativeMinStock_ThrowsAndValuesUnchanged()
    {
        var inventory = new StoreInventory(10m);

        var ex = Assert.Throws<DomainValidationException>(() => inventory.SetStock(10m, -1));

        Assert.Equal("Min stock cannot be negative.", ex.Message);
        Assert.Equal(10m, inventory.Stock);
        Assert.Equal(10, inventory.MinStock);
    }

    [Fact]
    public void SetStock_ValidValues_SetsStockAndMinStock()
    {
        var inventory = new StoreInventory(10m);

        inventory.SetStock(5m, 3);

        Assert.Equal(5m, inventory.Stock);
        Assert.Equal(3, inventory.MinStock);
    }

    [Fact]
    public void SetStock_ZeroValues_Accepts()
    {
        var inventory = new StoreInventory(10m);

        inventory.SetStock(0m, 0);

        Assert.Equal(0m, inventory.Stock);
        Assert.Equal(0, inventory.MinStock);
    }
}
