using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Sales;

namespace ArggonStores.Application.Dashboard;

public class DashboardService : IDashboardService
{
    // Turnover windows cover 30 store-local calendar days (the current window
    // additionally includes today's elapsed portion); stores without a
    // resolvable timezone keep the legacy rolling UTC instants.
    private const int TurnoverWindowDays = 30;

    private readonly IDashboardRepository _dashboardRepository;
    private readonly IStoreSettingsRepository _storeSettingsRepository;

    public DashboardService(IDashboardRepository dashboardRepository, IStoreSettingsRepository storeSettingsRepository)
    {
        _dashboardRepository = dashboardRepository;
        _storeSettingsRepository = storeSettingsRepository;
    }

    public async Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var periods = await ComputeTurnoverPeriodsAsync(storeId, cancellationToken);
        var stats = await _dashboardRepository.GetDashboardStatsAsync(storeId, periods, cancellationToken);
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

    // Turnover windows anchored at store-local midnights (task
    // sales-filter-store-local-bounds): with a configured store timezone the
    // current window starts at the midnight of the local day 30 days ago and
    // the previous window covers exactly the 30 local days before that, so a
    // late-evening local sale counts toward the local day it belongs to. The
    // windows stay contiguous ([previousFrom, currentFrom) then [currentFrom,
    // now)) — no sale is counted twice or dropped. Stores without a
    // resolvable timezone keep the exact rolling UTC instants.
    internal Task<DashboardTurnoverPeriodsUtc> ComputeTurnoverPeriodsAsync(Guid? storeId, CancellationToken cancellationToken)
        => ComputeTurnoverPeriodsAsync(storeId, DateTime.UtcNow, cancellationToken);

    // nowUtc overload is the test seam: the production path always passes the
    // current instant, unit tests pass a fixed one for deterministic bounds.
    internal async Task<DashboardTurnoverPeriodsUtc> ComputeTurnoverPeriodsAsync(Guid? storeId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        TimeZoneInfo? storeTimeZone = null;
        if (storeId.HasValue && storeId.Value != Guid.Empty)
        {
            var storeSettings = await _storeSettingsRepository.GetByStoreIdAsync(storeId.Value, cancellationToken);
            storeTimeZone = SaleService.TryResolveTimeZone(storeSettings?.Timezone);
        }

        if (storeTimeZone is null)
        {
            return new DashboardTurnoverPeriodsUtc
            {
                NowUtc = nowUtc,
                CurrentFromUtc = nowUtc.AddDays(-TurnoverWindowDays),
                PreviousFromUtc = nowUtc.AddDays(-(2 * TurnoverWindowDays))
            };
        }

        var localToday = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, storeTimeZone).Date;
        return new DashboardTurnoverPeriodsUtc
        {
            NowUtc = nowUtc,
            CurrentFromUtc = ConvertLocalMidnightToUtc(localToday.AddDays(-TurnoverWindowDays), storeTimeZone),
            PreviousFromUtc = ConvertLocalMidnightToUtc(localToday.AddDays(-(2 * TurnoverWindowDays)), storeTimeZone)
        };
    }

    private static DateTime ConvertLocalMidnightToUtc(DateTime localDate, TimeZoneInfo storeTimeZone)
    {
        var unspecified = DateTime.SpecifyKind(localDate, DateTimeKind.Unspecified);
        // Midnight can only fall inside a DST gap in exotic zones; treat the
        // gap start's offset as authoritative so we still get a valid instant.
        return storeTimeZone.IsInvalidTime(unspecified)
            ? unspecified - storeTimeZone.GetUtcOffset(unspecified)
            : TimeZoneInfo.ConvertTimeToUtc(unspecified, storeTimeZone);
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
