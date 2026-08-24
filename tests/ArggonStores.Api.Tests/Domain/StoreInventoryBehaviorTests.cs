using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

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

    [Fact]
    public void Update_WithTrackedTwin_MergesStockAndMarksModified()
    {
        var dbName = $"StoreInventoryUpdate_Merge_{Guid.NewGuid()}";
        using var context = CreateContext(dbName);

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        context.SaveChanges();

        var twin = new StoreInventory(inventory.Id, storeId, productId, 80m, 5, DateTime.UtcNow);

        var repo = new StoreInventoryRepository(context);

        repo.Update(twin);

        var tracked = context.StoreInventories.Local.First(si => si.Id == inventory.Id);
        Assert.Same(inventory, tracked);
        Assert.Equal(80m, tracked.Stock);
        Assert.Equal(5, tracked.MinStock);
        Assert.Equal(EntityState.Modified, context.Entry(tracked).State);
        Assert.Equal(twin.RowVersion, context.Entry(tracked).Property(si => si.RowVersion).OriginalValue);
    }

    [Fact]
    public async Task Update_WithTrackedTwin_PersistsMergedStockAfterSave()
    {
        var dbName = $"StoreInventoryUpdate_Persist_{Guid.NewGuid()}";
        await using var context = CreateContext(dbName);

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        await context.SaveChangesAsync();

        var twin = new StoreInventory(inventory.Id, storeId, productId, 80m, 5, DateTime.UtcNow);

        var repo = new StoreInventoryRepository(context);
        repo.Update(twin);

        await context.SaveChangesAsync();

        await using var verifyContext = CreateContext(dbName);
        var persisted = await verifyContext.StoreInventories.FindAsync(inventory.Id);

        Assert.NotNull(persisted);
        Assert.Equal(80m, persisted.Stock);
        Assert.Equal(5, persisted.MinStock);
    }

    [Fact]
    public void Update_WithTrackedTwin_UsesIncomingRowVersionAsConcurrencyToken()
    {
        var dbName = $"StoreInventoryUpdate_IncomingToken_{Guid.NewGuid()}";
        using var context = CreateContext(dbName);

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        context.SaveChanges();

        var trackedToken = new byte[] { 0x0A, 0x0B, 0x0C, 0x0D };
        context.Entry(inventory).Property(si => si.RowVersion).CurrentValue = trackedToken;

        var twin = new StoreInventory(inventory.Id, storeId, productId, 80m, 5, DateTime.UtcNow);
        var twinToken = twin.RowVersion;

        Assert.NotEqual(trackedToken, twinToken);

        var repo = new StoreInventoryRepository(context);

        repo.Update(twin);

        var tracked = context.StoreInventories.Local.Single(si => si.Id == inventory.Id);
        Assert.Same(inventory, tracked);
        Assert.Equal(80m, tracked.Stock);
        Assert.Equal(5, tracked.MinStock);
        Assert.Equal(EntityState.Modified, context.Entry(tracked).State);
        Assert.Equal(twinToken, context.Entry(tracked).Property(si => si.RowVersion).OriginalValue);
        Assert.Equal(trackedToken, context.Entry(tracked).Property(si => si.RowVersion).CurrentValue);
    }

    [Fact]
    public void Update_SameReference_DelegatesToBaseUpdate()
    {
        var dbName = $"StoreInventoryUpdate_SameRef_{Guid.NewGuid()}";
        using var context = CreateContext(dbName);

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        context.SaveChanges();

        var repo = new StoreInventoryRepository(context);
        repo.Update(inventory);

        var entry = context.Entry(inventory);
        Assert.Equal(EntityState.Modified, entry.State);
    }

    [Fact]
    public void Update_NoTrackedTwin_DelegatesToBaseUpdate()
    {
        var dbName = $"StoreInventoryUpdate_NoTwin_{Guid.NewGuid()}";
        using var context = CreateContext(dbName);

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        var repo = new StoreInventoryRepository(context);
        repo.Update(inventory);

        var entry = context.Entry(inventory);
        Assert.Equal(EntityState.Modified, entry.State);
    }

    private static PosDbContext CreateContext(string dbName)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        var context = new PosDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }
}
