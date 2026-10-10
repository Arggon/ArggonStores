using ArggonStores.Application.Dashboard;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Sales;
using Moq;

namespace ArggonStores.Tests.Services;

public class DashboardServiceTests
{
    [Fact]
    public async Task GetStatsAsync_ReturnsAggregatedValuesFromRepository()
    {
        var productId = Guid.NewGuid();
        var repo = new Mock<IDashboardRepository>();
        repo.Setup(r => r.GetDashboardStatsAsync(It.IsAny<Guid?>(), It.IsAny<DashboardTurnoverPeriodsUtc>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DashboardStatsQueryResult
            {
                TotalSkuCount = 5,
                InventoryValue = 250m,
                LowStockCount = 2,
                OutOfStockCount = 1,
                UnitsSoldCurrentPeriod = 20,
                UnitsSoldPreviousPeriod = 10,
                TotalStock = 100m,
                StockByCategory = new List<CategoryStockQueryItem>
                {
                    new() { CategoryName = "Dairy", TotalStock = 50m },
                    new() { CategoryName = "Produce", TotalStock = 30m },
                    new() { CategoryName = "Bakery", TotalStock = 15m },
                    new() { CategoryName = "Beverages", TotalStock = 5m }
                }
            });
        repo.Setup(r => r.GetCriticalStockAlertsAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CriticalStockQueryItem>
            {
                new() { ProductId = productId, ProductName = "Milk", Barcode = "123", CurrentStock = 3m, MinStock = 10, CategoryName = "Dairy" }
            });
        repo.Setup(r => r.GetRecentMovementsAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RecentMovementQueryItem>
            {
                new() { Id = Guid.NewGuid(), ProductName = "Milk", Type = "Inbound", Quantity = 5m, CreatedAt = DateTime.UtcNow, UserName = "System" }
            });

        var service = new DashboardService(repo.Object, new Mock<IStoreSettingsRepository>().Object);
        var result = await service.GetStatsAsync(Guid.NewGuid());

        Assert.Equal(5, result.TotalSkuCount);
        Assert.Equal(250m, result.InventoryValue);
        Assert.Equal(2, result.LowStockCount);
        Assert.Equal(1, result.OutOfStockCount);

        var alert = Assert.Single(result.CriticalStockAlerts);
        Assert.Equal("Milk", alert.Name);
        Assert.Equal("Dairy", alert.CategoryName);

        var movement = Assert.Single(result.RecentMovements);
        Assert.Equal("Inbound", movement.Type);
        Assert.Equal(5m, movement.Quantity);

        // Top 3 categories plus an aggregated "Other" bucket.
        Assert.Equal(4, result.StockByCategory.Count);
        Assert.Equal("Dairy", result.StockByCategory[0].CategoryName);
        Assert.Equal(50, result.StockByCategory[0].TotalStock);
        Assert.Equal("Other", result.StockByCategory[3].CategoryName);
        Assert.Equal(5, result.StockByCategory[3].TotalStock);

        // 20 / 100 = 0.20; (20 - 10) / 100 = 0.10.
        Assert.Equal(0.2m, result.TurnoverRate);
        Assert.Equal(0.1m, result.TurnoverRateChange);
    }

    [Fact]
    public async Task GetStatsAsync_GlobalPath_ReturnsSameShape()
    {
        var repo = new Mock<IDashboardRepository>();
        repo.Setup(r => r.GetDashboardStatsAsync(null, It.IsAny<DashboardTurnoverPeriodsUtc>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DashboardStatsQueryResult
            {
                TotalSkuCount = 3,
                InventoryValue = 0m,
                LowStockCount = 0,
                OutOfStockCount = 0,
                TotalStock = 0m
            });
        repo.Setup(r => r.GetCriticalStockAlertsAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CriticalStockQueryItem>());
        repo.Setup(r => r.GetRecentMovementsAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RecentMovementQueryItem>());

        var service = new DashboardService(repo.Object, new Mock<IStoreSettingsRepository>().Object);
        var result = await service.GetStatsAsync();

        Assert.Equal(3, result.TotalSkuCount);
        Assert.Equal(0m, result.TurnoverRate);
        Assert.Empty(result.CriticalStockAlerts);
        Assert.Empty(result.RecentMovements);
        Assert.Empty(result.StockByCategory);
    }

    // ── Turnover windows anchored at store-local midnights (task
    //    sales-filter-store-local-bounds) ──

    private static IStoreSettingsRepository SettingsWithTimezone(string? timezone)
    {
        var repository = new Mock<IStoreSettingsRepository>();
        StoreSettings? settings = null;
        if (timezone is not null)
        {
            settings = new StoreSettings(Guid.NewGuid(), Guid.NewGuid());
            settings.UpdateTimezone(timezone);
        }

        repository
            .Setup(r => r.GetByStoreIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings);
        return repository.Object;
    }

    [Fact]
    public async Task ComputeTurnoverPeriods_NoTimezone_UsesRollingUtcInstants()
    {
        var service = new DashboardService(new Mock<IDashboardRepository>().Object, SettingsWithTimezone(null));
        var nowUtc = new DateTime(2026, 3, 5, 10, 15, 0, DateTimeKind.Utc);

        var periods = await service.ComputeTurnoverPeriodsAsync(Guid.NewGuid(), nowUtc, CancellationToken.None);

        Assert.Equal(nowUtc, periods.NowUtc);
        Assert.Equal(nowUtc.AddDays(-30), periods.CurrentFromUtc);
        Assert.Equal(nowUtc.AddDays(-60), periods.PreviousFromUtc);
    }

    [Fact]
    public async Task ComputeTurnoverPeriods_UtcMinus3Store_AnchorsAtLocalMidnights()
    {
        var service = new DashboardService(new Mock<IDashboardRepository>().Object, SettingsWithTimezone("America/Argentina/Buenos_Aires"));
        // 10:15 UTC = 07:15 of 2026-03-05 store-local.
        var nowUtc = new DateTime(2026, 3, 5, 10, 15, 0, DateTimeKind.Utc);

        var periods = await service.ComputeTurnoverPeriodsAsync(Guid.NewGuid(), nowUtc, CancellationToken.None);

        // Local midnights of 2026-02-03 (current window start, 30 local days
        // before today) and 2026-01-04 (previous window start) — fixed UTC-3.
        Assert.Equal(new DateTime(2026, 2, 3, 3, 0, 0, DateTimeKind.Utc), periods.CurrentFromUtc);
        Assert.Equal(new DateTime(2026, 1, 4, 3, 0, 0, DateTimeKind.Utc), periods.PreviousFromUtc);
        Assert.Equal(TimeSpan.FromDays(30), periods.CurrentFromUtc - periods.PreviousFromUtc);
        Assert.True(periods.CurrentFromUtc <= nowUtc);
    }

    [Fact]
    public async Task ComputeTurnoverPeriods_UtcPlus11Store_AnchorsAtLocalMidnights()
    {
        var service = new DashboardService(new Mock<IDashboardRepository>().Object, SettingsWithTimezone("Australia/Sydney"));
        // 21:00 UTC on 2026-03-02 is already 08:00 of 2026-03-03 in Sydney
        // (UTC+11 before DST ends on the first Sunday of April).
        var nowUtc = new DateTime(2026, 3, 2, 21, 0, 0, DateTimeKind.Utc);

        var periods = await service.ComputeTurnoverPeriodsAsync(Guid.NewGuid(), nowUtc, CancellationToken.None);

        // Local midnights of 2026-02-01 and 2026-01-02 at UTC+11.
        Assert.Equal(new DateTime(2026, 1, 31, 13, 0, 0, DateTimeKind.Utc), periods.CurrentFromUtc);
        Assert.Equal(new DateTime(2026, 1, 1, 13, 0, 0, DateTimeKind.Utc), periods.PreviousFromUtc);
        Assert.Equal(TimeSpan.FromDays(30), periods.CurrentFromUtc - periods.PreviousFromUtc);
    }

    [Fact]
    public async Task ComputeTurnoverPeriods_GlobalPath_SkipsSettingsLookup()
    {
        var settingsRepository = new Mock<IStoreSettingsRepository>();
        var service = new DashboardService(new Mock<IDashboardRepository>().Object, settingsRepository.Object);
        var nowUtc = new DateTime(2026, 3, 5, 10, 15, 0, DateTimeKind.Utc);

        var periods = await service.ComputeTurnoverPeriodsAsync(null, nowUtc, CancellationToken.None);

        Assert.Equal(nowUtc.AddDays(-30), periods.CurrentFromUtc);
        Assert.Equal(nowUtc.AddDays(-60), periods.PreviousFromUtc);
        settingsRepository.Verify(
            r => r.GetByStoreIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
