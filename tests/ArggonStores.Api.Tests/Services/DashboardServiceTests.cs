using ArggonStores.Application.Dashboard;
using ArggonStores.Domain.Abstractions;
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
        repo.Setup(r => r.GetDashboardStatsAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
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

        var service = new DashboardService(repo.Object);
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
        repo.Setup(r => r.GetDashboardStatsAsync(null, It.IsAny<CancellationToken>()))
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

        var service = new DashboardService(repo.Object);
        var result = await service.GetStatsAsync();

        Assert.Equal(3, result.TotalSkuCount);
        Assert.Equal(0m, result.TurnoverRate);
        Assert.Empty(result.CriticalStockAlerts);
        Assert.Empty(result.RecentMovements);
        Assert.Empty(result.StockByCategory);
    }
}
