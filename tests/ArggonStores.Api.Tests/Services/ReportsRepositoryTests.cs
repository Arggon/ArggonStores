using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Services;

public class ReportsRepositoryTests : IClassFixture<PostgreSqlDatabaseFixture<ReportsRepositoryTests>>
{
    private static readonly Guid StoreId = Guid.Parse("31313131-3131-3131-3131-313131313131");
    private static readonly Guid OtherStoreId = Guid.Parse("42424242-4242-4242-4242-424242424242");
    private readonly PostgreSqlDatabaseFixture<ReportsRepositoryTests> _fixture;

    public ReportsRepositoryTests(PostgreSqlDatabaseFixture<ReportsRepositoryTests> fixture) => _fixture = fixture;

    [Fact]
    public async Task Queries_AreStoreScoped_AndSkipVoidedSales()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        Guid yerba, leche;
        await using (var context = _fixture.CreateContext())
        {
            (yerba, leche) = Seed(context, now);
            await context.SaveChangesAsync();
        }

        await using var ctx = _fixture.CreateContext();
        var repo = new ReportsRepository(ctx);
        var from = now.AddDays(-1);
        var to = now.AddDays(1);

        var sales = await repo.GetCompletedSalesAsync(StoreId, from, to);
        Assert.Equal(2, sales.Count);
        Assert.Equal(300m, sales.Sum(s => s.Total));

        var top = await repo.GetTopProductsAsync(StoreId, from, to, 10);
        Assert.Equal(yerba, top[0].ProductId);
        Assert.Equal(200m, top[0].Revenue);
        Assert.Equal(2m, top[0].Quantity);
        Assert.Equal(leche, top[1].ProductId);

        var low = await repo.GetLowStockAsync(StoreId, 10);
        Assert.Equal([leche], low.Select(l => l.ProductId).ToArray());

        var counts = await repo.GetStockCountsAsync(StoreId);
        Assert.Equal((2, 1, 0), counts);

        var shifts = await repo.GetShiftsAsync(StoreId, from, to);
        Assert.Single(shifts);
        Assert.Equal(-50m, shifts[0].Difference);
        Assert.Equal("Laura Cajera", shifts[0].CashierName);
    }

    private static (Guid Yerba, Guid Leche) Seed(PosDbContext context, DateTime now)
    {
        context.Stores.Add(new Store(StoreId, "Almacén", "Calle 1", null, null, null, null, null, null, "almacen-rep", now));
        context.Stores.Add(new Store(OtherStoreId, "Otro", "Calle 2", null, null, null, null, null, null, "otro-rep", now));
        var cat = new Category { Id = Guid.NewGuid(), Name = "Almacén" };
        context.Categories.Add(cat);
        var yerba = new Product(Guid.NewGuid(), "779001", "Yerba 1kg", null, UnitType.Unit, 0.21m, cat.Id, now, true);
        var leche = new Product(Guid.NewGuid(), "779002", "Leche 1L", null, UnitType.Unit, 0.21m, cat.Id, now, true);
        context.Products.AddRange(yerba, leche);
        context.StoreInventories.AddRange(
            new StoreInventory(Guid.NewGuid(), StoreId, yerba.Id, 50m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreId, leche.Id, 0m, 10, now),
            new StoreInventory(Guid.NewGuid(), OtherStoreId, yerba.Id, 0m, 10, now));

        var s1 = new Sale(Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-1", null, null, 200m, 0m, 200m, 0m, 0m, SaleStatus.Completed, now);
        var s2 = new Sale(Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-2", null, null, 100m, 0m, 100m, 0m, 0m, SaleStatus.Completed, now);
        var voided = new Sale(Guid.NewGuid(), Guid.NewGuid(), StoreId, "R-3", null, null, 999m, 0m, 999m, 0m, 0m, SaleStatus.Voided, now);
        var other = new Sale(Guid.NewGuid(), Guid.NewGuid(), OtherStoreId, "R-4", null, null, 777m, 0m, 777m, 0m, 0m, SaleStatus.Completed, now);
        context.Sales.AddRange(s1, s2, voided, other);
        context.SaleItems.AddRange(
            new SaleItem(Guid.NewGuid(), s1.Id, yerba.Id, "Yerba 1kg", "779001", 100m, 2m, 0.21m),
            new SaleItem(Guid.NewGuid(), s2.Id, leche.Id, "Leche 1L", "779002", 100m, 1m, 0.21m),
            new SaleItem(Guid.NewGuid(), voided.Id, leche.Id, "Leche 1L", "779002", 999m, 1m, 0.21m),
            new SaleItem(Guid.NewGuid(), other.Id, leche.Id, "Leche 1L", "779002", 777m, 1m, 0.21m));

        var cashier = new User { Id = Guid.NewGuid(), Username = "cajera", PasswordHash = "x", FullName = "Laura Cajera", Role = UserRole.Cashier, StoreId = StoreId, IsActive = true, CreatedAt = now };
        context.Users.Add(cashier);
        context.CashShifts.Add(new CashShift
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            CashierId = cashier.Id,
            OpenedAt = now.AddHours(-2),
            ClosedAt = now,
            OpeningBalance = 1000m,
            ExpectedBalance = 1300m,
            ClosingBalance = 1250m,
            Difference = -50m,
            Status = CashShiftStatus.Closed,
        });
        return (yerba.Id, leche.Id);
    }
}
