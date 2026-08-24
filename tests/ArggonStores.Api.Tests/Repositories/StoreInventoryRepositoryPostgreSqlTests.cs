using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// PostgreSQL-backed tests for the atomic stock restoration
/// (<see cref="StoreInventoryRepository.TryRestoreStockAtomicallyAsync"/>).
/// EF InMemory cannot execute set-based updates (<c>ExecuteUpdateAsync</c>),
/// so the unconditional increment without a prior tracked read, and the
/// concurrency-token refresh, must be proven against a real PostgreSQL
/// instance (shared "postgres" collection fixture).
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class StoreInventoryRepositoryPostgreSqlTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    public StoreInventoryRepositoryPostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _databaseName = $"store_inventory_restore_{Guid.NewGuid():N}";
        _connectionString = fixture.GetConnectionString(_databaseName);
    }

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Restore_WithoutPriorTrackedRead_IncrementsPersistedStock()
    {
        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();

        await SeedInventoryAsync(storeId, productId, 10m);

        await using (var context = CreateContext())
        {
            Assert.Empty(context.StoreInventories.Local);

            var repository = new StoreInventoryRepository(context);
            var restored = await repository.TryRestoreStockAtomicallyAsync(storeId, productId, 5m);

            Assert.True(restored);
        }

        await using var verificationContext = CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.Equal(15m, persisted.Stock);
    }

    [Fact]
    public async Task Restore_BumpsRowVersionAndUpdatedAt()
    {
        var storeId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var seededAt = DateTime.UtcNow.AddMinutes(-5);

        var seeded = await SeedInventoryAsync(storeId, productId, 10m, seededAt);
        var originalRowVersion = seeded.RowVersion;

        await using (var context = CreateContext())
        {
            var repository = new StoreInventoryRepository(context);
            await repository.TryRestoreStockAtomicallyAsync(storeId, productId, 1m);
        }

        await using var verificationContext = CreateContext();
        var persisted = await verificationContext.StoreInventories.SingleAsync(si => si.StoreId == storeId && si.ProductId == productId);

        Assert.NotEqual(originalRowVersion, persisted.RowVersion);
        Assert.True(persisted.UpdatedAt > seededAt);
    }

    [Fact]
    public async Task Restore_NonExistentInventory_ReturnsFalseAndPersistsNothing()
    {
        await using var context = CreateContext();
        Assert.Empty(context.StoreInventories);

        var repository = new StoreInventoryRepository(context);
        var restored = await repository.TryRestoreStockAtomicallyAsync(Guid.NewGuid(), Guid.NewGuid(), 5m);

        Assert.False(restored);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }

    private async Task<StoreInventory> SeedInventoryAsync(Guid storeId, Guid productId, decimal stock, DateTime? createdAt = null)
    {
        var now = DateTime.UtcNow;

        await using var context = CreateContext();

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
