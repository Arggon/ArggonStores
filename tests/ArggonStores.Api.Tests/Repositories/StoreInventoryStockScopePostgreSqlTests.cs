using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// #1034 / ADR-0008: <c>GetStockForProductIdsAsync</c> must take an explicit
/// <c>StoreId</c> predicate as the second check beside <c>HasQueryFilter</c>.
/// Under <c>RunAsPlatform</c> the ambient filter is off — without the predicate
/// both stores' rows for a shared product id would return.
/// </summary>
public class StoreInventoryStockScopePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<StoreInventoryStockScopePostgreSqlTests>>
{
    private static readonly Guid StoreA = Guid.Parse("a1034000-0000-0000-0000-00000000000a");
    private static readonly Guid StoreB = Guid.Parse("b1034000-0000-0000-0000-00000000000b");
    private static readonly Guid ProductId = Guid.Parse("c1034000-0000-0000-0000-0000000000cc");

    private readonly PostgreSqlDatabaseFixture<StoreInventoryStockScopePostgreSqlTests> _fixture;

    public StoreInventoryStockScopePostgreSqlTests(
        PostgreSqlDatabaseFixture<StoreInventoryStockScopePostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetStockForProductIdsAsync_UnderPlatform_ReturnsOnlyRequestedStore()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(StoreA, "Stock Store A", "1 A St", null, null, null, null, null, null, "stock-a-1034", now));
            seed.Stores.Add(new Store(StoreB, "Stock Store B", "1 B St", null, null, null, null, null, null, "stock-b-1034", now));
            var categoryId = Guid.Parse("d1034000-0000-0000-0000-0000000000dd");
            seed.Categories.Add(new Category { Id = categoryId, Name = "Stock Cat 1034" });
            seed.Products.Add(new Product(ProductId, "1034001", "Shared Stock Product", null, UnitType.Unit, 0m, categoryId, now, true));
            seed.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreA, ProductId, 10m, 0, now));
            seed.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreB, ProductId, 99m, 0, now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var repo = new StoreInventoryRepository(ctx);

        // Red proof: under RunAsPlatform the HasQueryFilter is bypassed. The explicit
        // StoreId predicate must still return only store A's row. Dropping
        // `si.StoreId == storeId` from GetStockForProductIdsAsync makes Assert.Single fail
        // (both A=10 and B=99 come back).
        List<StoreInventory> underPlatform;
        using (tenant.RunAsPlatform("test-1034-stock-scope-red-proof"))
        {
            underPlatform = await repo.GetStockForProductIdsAsync(StoreA, [ProductId]);
        }

        Assert.Single(underPlatform);
        Assert.Equal(StoreA, underPlatform[0].StoreId);
        Assert.Equal(10m, underPlatform[0].Stock);

        // Same method under store A tenant also returns only A (filter + predicate).
        using (tenant.RunAs(StoreA, "test-1034-stock-scope-store-a"))
        {
            var underStore = await repo.GetStockForProductIdsAsync(StoreA, [ProductId]);
            Assert.Single(underStore);
            Assert.Equal(10m, underStore[0].Stock);
        }

        // Asking for store B under platform returns B only — not A's 10.
        using (tenant.RunAsPlatform("test-1034-stock-scope-store-b"))
        {
            var storeBOnly = await repo.GetStockForProductIdsAsync(StoreB, [ProductId]);
            Assert.Single(storeBOnly);
            Assert.Equal(StoreB, storeBOnly[0].StoreId);
            Assert.Equal(99m, storeBOnly[0].Stock);
        }
    }
}
