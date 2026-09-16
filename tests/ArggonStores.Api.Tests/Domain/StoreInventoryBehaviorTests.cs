using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Domain;

public class StoreInventoryBehaviorTests : IClassFixture<PostgreSqlDatabaseFixture<StoreInventoryBehaviorTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoreInventoryBehaviorTests> _fixture;

    public StoreInventoryBehaviorTests(PostgreSqlDatabaseFixture<StoreInventoryBehaviorTests> fixture)
    {
        _fixture = fixture;
    }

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

        var ex = Assert.Throws<InsufficientStockException>(() => inventory.DeductStock(11m));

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
    public async Task Update_WithTrackedTwin_MergesStockAndMarksModified()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await SeedStoreAndProductAsync(context, storeId, productId);

        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        await context.SaveChangesAsync();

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
        await using var scope = await _fixture.BeginScopeAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        Guid inventoryId;

        await using (var context = scope.CreateContext())
        {
            await SeedStoreAndProductAsync(context, storeId, productId);

            var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);
            inventoryId = inventory.Id;

            context.StoreInventories.Add(inventory);
            await context.SaveChangesAsync();

            var twin = new StoreInventory(inventory.Id, storeId, productId, 80m, 5, DateTime.UtcNow);

            var repo = new StoreInventoryRepository(context);
            repo.Update(twin);

            await context.SaveChangesAsync();
        }

        await using var verifyContext = scope.CreateContext();
        var persisted = await verifyContext.StoreInventories.FindAsync(inventoryId);

        Assert.NotNull(persisted);
        Assert.Equal(80m, persisted.Stock);
        Assert.Equal(5, persisted.MinStock);
    }

    [Fact]
    public async Task Update_WithTrackedTwin_UsesIncomingRowVersionAsConcurrencyToken()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await SeedStoreAndProductAsync(context, storeId, productId);

        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        await context.SaveChangesAsync();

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
    public async Task Update_SameReference_DelegatesToBaseUpdate()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await SeedStoreAndProductAsync(context, storeId, productId);

        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        context.StoreInventories.Add(inventory);
        await context.SaveChangesAsync();

        var repo = new StoreInventoryRepository(context);
        repo.Update(inventory);

        var entry = context.Entry(inventory);
        Assert.Equal(EntityState.Modified, entry.State);
    }

    [Fact]
    public async Task Update_NoTrackedTwin_DelegatesToBaseUpdate()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, 100m, 10, DateTime.UtcNow);

        var repo = new StoreInventoryRepository(context);
        repo.Update(inventory);

        var entry = context.Entry(inventory);
        Assert.Equal(EntityState.Modified, entry.State);
    }

    private static async Task SeedStoreAndProductAsync(PosDbContext context, Guid storeId, Guid productId)
    {
        var now = DateTime.UtcNow;
        var categoryId = Guid.NewGuid();

        context.Categories.Add(new Category { Id = categoryId, Name = $"Category {categoryId}" });
        context.Stores.Add(new Store(storeId, $"Store {storeId}", "123 Test Ave", null, null, null, null, null, null, $"store-{storeId:N}", now));
        context.Products.Add(new Product(productId, productId.ToString("N")[..13], $"Product {productId}", null, UnitType.Unit, 0m, categoryId, now, true));

        await context.SaveChangesAsync();
    }
}
