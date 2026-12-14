using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Repositories;

public class StoreInventoryRepositoryPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<StoreInventoryRepositoryPostgreSqlTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoreInventoryRepositoryPostgreSqlTests> _fixture;

    public StoreInventoryRepositoryPostgreSqlTests(PostgreSqlDatabaseFixture<StoreInventoryRepositoryPostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Restore_WithoutPriorTrackedRead_IncrementsPersistedStock()
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await SeedInventoryAsync(storeId, productId, 10m);

        await using (var context = _fixture.CreateContext())
        {
            Assert.Empty(context.StoreInventories.Local);

            var repository = new StoreInventoryRepository(context);
            var restored = await repository.TryRestoreStockAtomicallyAsync(storeId, productId, 5m);

            Assert.True(restored);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.Equal(15m, persisted.Stock);
    }

    [Fact]
    public async Task Restore_BumpsRowVersionAndUpdatedAt()
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var seededAt = DateTime.UtcNow.AddMinutes(-5);

        var seeded = await SeedInventoryAsync(storeId, productId, 10m, seededAt);
        var originalRowVersion = seeded.RowVersion;

        await using (var context = _fixture.CreateContext())
        {
            var repository = new StoreInventoryRepository(context);
            await repository.TryRestoreStockAtomicallyAsync(storeId, productId, 1m);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.NotEqual(originalRowVersion, persisted.RowVersion);
        Assert.True(persisted.UpdatedAt > seededAt);
    }

    [Fact]
    public async Task Restore_NonExistentInventory_ReturnsFalseAndPersistsNothing()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = _fixture.CreateContext();
        Assert.Empty(context.StoreInventories);

        var repository = new StoreInventoryRepository(context);
        var restored = await repository.TryRestoreStockAtomicallyAsync(Guid.NewGuid(), Guid.NewGuid(), 5m);

        Assert.False(restored);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Deduct_NonPositiveQuantity_ThrowsAndLeavesStock(decimal quantity)
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await SeedInventoryAsync(storeId, productId, 10m);

        await using (var context = _fixture.CreateContext())
        {
            var repository = new StoreInventoryRepository(context);

            var ex = await Assert.ThrowsAsync<DomainValidationException>(() => repository.TryDeductStockAtomicallyAsync(storeId, productId, quantity));

            Assert.Equal("Quantity must be greater than zero.", ex.Message);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.Equal(10m, persisted.Stock);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task Restore_NonPositiveQuantity_ThrowsAndLeavesStock(decimal quantity)
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await SeedInventoryAsync(storeId, productId, 10m);

        await using (var context = _fixture.CreateContext())
        {
            var repository = new StoreInventoryRepository(context);

            var ex = await Assert.ThrowsAsync<DomainValidationException>(() => repository.TryRestoreStockAtomicallyAsync(storeId, productId, quantity));

            Assert.Equal("Quantity must be greater than zero.", ex.Message);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.Equal(10m, persisted.Stock);
    }

    [Theory]
    [InlineData(10, 3, 7)]
    [InlineData(5, 5, 0)]
    public async Task Deduct_WithEnoughStock_ReturnsTrueAndLowersStock(decimal stock, decimal quantity, decimal expectedStock)
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await SeedInventoryAsync(storeId, productId, stock);

        await using (var context = _fixture.CreateContext())
        {
            var repository = new StoreInventoryRepository(context);
            var deducted = await repository.TryDeductStockAtomicallyAsync(storeId, productId, quantity);

            Assert.True(deducted);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.Equal(expectedStock, persisted.Stock);
    }

    [Fact]
    public async Task Deduct_WithoutEnoughStock_ReturnsFalseAndLeavesStock()
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await SeedInventoryAsync(storeId, productId, 10m);

        await using (var context = _fixture.CreateContext())
        {
            var repository = new StoreInventoryRepository(context);
            var deducted = await repository.TryDeductStockAtomicallyAsync(storeId, productId, 11m);

            Assert.False(deducted);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.Equal(10m, persisted.Stock);
    }

    [Fact]
    public async Task Deduct_BumpsRowVersionAndUpdatedAt()
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var seededAt = DateTime.UtcNow.AddMinutes(-5);

        var seeded = await SeedInventoryAsync(storeId, productId, 10m, seededAt);
        var originalRowVersion = seeded.RowVersion;

        await using (var context = _fixture.CreateContext())
        {
            var repository = new StoreInventoryRepository(context);
            await repository.TryDeductStockAtomicallyAsync(storeId, productId, 1m);
        }

        await using var verificationContext = _fixture.CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.NotEqual(originalRowVersion, persisted.RowVersion);
        Assert.True(persisted.UpdatedAt > seededAt);
    }


    private async Task<StoreInventory> SeedInventoryAsync(Guid storeId, Guid productId, decimal stock, DateTime? createdAt = null)
    {
        var now = DateTime.UtcNow;

        await using var context = _fixture.CreateContext();

        var categoryId = Guid.NewGuid();
        context.Categories.Add(new Category { Id = categoryId, Name = $"Restore Test Category {categoryId}" });
        context.Stores.Add(new Store(storeId, $"Restore Test Store {storeId}", "123 Restore Ave", null, null, null, null, null, null, $"restore-{storeId:N}", now));
        context.Products.Add(new Product(productId, productId.ToString("N")[..13], $"Restore Test Product {productId}", null, UnitType.Unit, 0m, categoryId, now, true));

        var inventory = new StoreInventory(Guid.NewGuid(), storeId, productId, stock, 1, createdAt ?? now);
        context.StoreInventories.Add(inventory);

        await context.SaveChangesAsync();

        return inventory;
    }
}
