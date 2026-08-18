using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Sales;

namespace ArggonStores.Application.Dashboard;

public class DashboardService : IDashboardService
{
    private readonly IDashboardRepository _dashboardRepository;

    public DashboardService(IDashboardRepository dashboardRepository)
    {
        _dashboardRepository = dashboardRepository;
    }

    public async Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var stats = await _dashboardRepository.GetDashboardStatsAsync(storeId, cancellationToken);
        var alerts = await _dashboardRepository.GetCriticalStockAlertsAsync(storeId, cancellationToken);
        var movements = await _dashboardRepository.GetRecentMovementsAsync(storeId, cancellationToken);

        var stockByCategory = BuildStockByCategory(stats.StockByCategory);
        var averageInventory = (double)stats.TotalStock;

        return new DashboardStatsResponse
        {
            TotalSkuCount = stats.TotalSkuCount,
            InventoryValue = stats.InventoryValue,
            LowStockCount = stats.LowStockCount,
            OutOfStockCount = stats.OutOfStockCount,
            CriticalStockAlerts = alerts
                .Select(a => new CriticalStockAlertDto
                {
                    ProductId = a.ProductId,
                    Name = a.ProductName,
                    Barcode = a.Barcode ?? "",
                    CurrentStock = (int)decimal.Truncate(a.CurrentStock),
                    MinStock = a.MinStock,
                    CategoryName = a.CategoryName
                })
                .ToList(),
            RecentMovements = movements
                .Select(m => new RecentMovementDto
                {
                    Id = m.Id,
                    ProductName = m.ProductName,
                    Type = m.Type,
                    Quantity = m.Quantity,
                    CreatedAt = m.CreatedAt,
                    UserName = m.UserName
                })
                .ToList(),
            StockByCategory = stockByCategory,
            TurnoverRate = ComputeTurnover(stats.UnitsSoldCurrentPeriod, averageInventory),
            TurnoverRateChange = ComputeTurnoverChange(
                stats.UnitsSoldCurrentPeriod,
                stats.UnitsSoldPreviousPeriod,
                averageInventory)
        };
    }

    private static List<CategoryStockDto> BuildStockByCategory(List<CategoryStockQueryItem> categoryTotals)
    {
        var totalStock = categoryTotals.Sum(c => c.TotalStock);

        var result = categoryTotals
            .Take(3)
            .Select(c => new CategoryStockDto
            {
                CategoryName = c.CategoryName,
                TotalStock = (int)decimal.Truncate(c.TotalStock),
                Percentage = totalStock > 0 ? decimal.Round(c.TotalStock / totalStock * 100m, 2) : 0m
            })
            .ToList();

        var otherStock = categoryTotals
            .Skip(3)
            .Sum(c => c.TotalStock);

        if (otherStock > 0)
        {
            result.Add(new CategoryStockDto
            {
                CategoryName = "Other",
                TotalStock = (int)decimal.Truncate(otherStock),
                Percentage = totalStock > 0 ? decimal.Round(otherStock / totalStock * 100m, 2) : 0m
            });
        }

        return result;
    }

    private static decimal ComputeTurnover(double unitsSold, double averageInventory)
    {
        return averageInventory > 0 ? decimal.Round((decimal)(unitsSold / averageInventory), 2) : 0m;
    }

    private static decimal ComputeTurnoverChange(double currentPeriod, double previousPeriod, double averageInventory)
    {
        if (averageInventory <= 0)
            return 0m;

        var currentRate = currentPeriod / averageInventory;
        var previousRate = previousPeriod / averageInventory;
        return decimal.Round((decimal)(currentRate - previousRate), 2);
    }
}
