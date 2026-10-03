using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Services;

public class DashboardRepositoryTests : IClassFixture<PostgreSqlDatabaseFixture<DashboardRepositoryTests>>
{
    private readonly PostgreSqlDatabaseFixture<DashboardRepositoryTests> _fixture;

    private static readonly Guid StoreId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public DashboardRepositoryTests(PostgreSqlDatabaseFixture<DashboardRepositoryTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetDashboardStatsAsync_ComputesAggregationsInDatabase()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        Seed(context);

        var repo = new DashboardRepository(context);
        var result = await repo.GetDashboardStatsAsync(StoreId, LegacyUtcPeriods());

        Assert.Equal(3, result.TotalSkuCount);
        Assert.Equal(80m, result.InventoryValue);          // 5*10 + 15*2
        Assert.Equal(1, result.LowStockCount);             // only stock 5 (0 < 5 < 10)
        Assert.Equal(1, result.OutOfStockCount);           // stock 0
        Assert.Equal(20m, result.TotalStock);              // 5 + 15 + 0
        Assert.Equal(3d, result.UnitsSoldCurrentPeriod);   // current sale item qty
        Assert.Equal(2d, result.UnitsSoldPreviousPeriod);  // previous sale item qty

        var dairy = result.StockByCategory.Single(c => c.CategoryName == "Dairy");
        Assert.Equal(20m, dairy.TotalStock);
    }

    [Fact]
    public async Task GetDashboardStatsAsync_GlobalPath_CountsActiveProducts()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        Seed(context);

        var repo = new DashboardRepository(context);
        var result = await repo.GetDashboardStatsAsync(null, LegacyUtcPeriods());

        // 2 active products (the inactive one is not counted).
        Assert.Equal(2, result.TotalSkuCount);
    }

    [Fact]
    public async Task GetCriticalStockAlertsAsync_ReturnsOnlyTopSubset()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        Seed(context);

        var repo = new DashboardRepository(context);
        var alerts = await repo.GetCriticalStockAlertsAsync(StoreId);

        // Store-scoped critical alerts include out-of-stock items (Stock < 10), so
        // P1 (stock 5) and P3 (stock 0) are both returned, ordered by current stock.
        Assert.Equal(2, alerts.Count);
        Assert.Equal("P3", alerts[0].ProductName); // lowest stock first
        var alert = alerts.Single(a => a.ProductName == "P1");
        Assert.Equal("Dairy", alert.CategoryName);
        Assert.Equal(5m, alert.CurrentStock);
    }

    [Fact]
    public async Task GetRecentMovementsAsync_ReturnsRecentMovementsWithNames()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        Seed(context);

        var repo = new DashboardRepository(context);
        var movements = await repo.GetRecentMovementsAsync(StoreId);

        var movement = Assert.Single(movements);
        Assert.Equal("P1", movement.ProductName);
        Assert.Equal("Inbound", movement.Type);
        Assert.Equal(5m, movement.Quantity);
        Assert.Equal("System", movement.UserName);
    }

    // The rolling UTC windows the repository falls back to when the store has
    // no configured timezone — the semantics the seeded now / now−40d sales
    // were written against.
    private static DashboardTurnoverPeriodsUtc LegacyUtcPeriods() => new()
    {
        NowUtc = DateTime.UtcNow,
        CurrentFromUtc = DateTime.UtcNow.AddDays(-30),
        PreviousFromUtc = DateTime.UtcNow.AddDays(-60)
    };

    private static void Seed(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Store", "Addr", null, null, null, null, null, null, "store", now);
        context.Stores.Add(store);

        var dairy = new Category { Id = Guid.NewGuid(), Name = "Dairy" };
        var bakery = new Category { Id = Guid.NewGuid(), Name = "Bakery" };
        context.Categories.AddRange(dairy, bakery);

        var p1 = new Product(Guid.NewGuid(), "111", "P1", null, UnitType.Unit, 0.1m, dairy.Id, now, true);
        var p2 = new Product(Guid.NewGuid(), "222", "P2", null, UnitType.Unit, 0.1m, dairy.Id, now, true);
        var p3 = new Product(Guid.NewGuid(), "333", "P3", null, UnitType.Unit, 0.1m, bakery.Id, now, false);
        context.Products.AddRange(p1, p2, p3);

        context.StoreInventories.AddRange(
            new StoreInventory(Guid.NewGuid(), StoreId, p1.Id, 5m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreId, p2.Id, 15m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreId, p3.Id, 0m, 10, now));

        context.StoreProductPrices.AddRange(
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = p1.Id, Price = 10m, UpdatedAt = now },
            new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = p2.Id, Price = 2m, UpdatedAt = now });

        var currentSale = new Sale(
            Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-1", null, null,
            30m, 3m, 33m, 0m, 0m, SaleStatus.Completed, now);
        var previousSale = new Sale(
            Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-2", null, null,
            20m, 2m, 22m, 0m, 0m, SaleStatus.Completed, now.AddDays(-40));
        context.Sales.AddRange(currentSale, previousSale);

        context.SaleItems.AddRange(
            new SaleItem(Guid.NewGuid(), currentSale.Id, p1.Id, "P1", "111", 10m, 3m, 0.1m),
            new SaleItem(Guid.NewGuid(), previousSale.Id, p1.Id, "P1", "111", 10m, 2m, 0.1m));

        context.StockMovements.Add(new StockMovement
        {
            Id = Guid.NewGuid(),
            ProductId = p1.Id,
            StoreId = StoreId,
            Quantity = 5m,
            Type = MovementType.Inbound,
            CreatedAt = now
        });

        context.SaveChanges();
    }
}
