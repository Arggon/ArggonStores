namespace ArggonStores.Domain.Abstractions;

/// <summary>
/// Repository of purpose-built dashboard aggregation queries. All SUM/AVG/COUNT
/// and GROUP BY computations are pushed to the database; only reduced sub-sets
/// (critical stock alerts and recent movements) resolve names client-side.
/// </summary>
public interface IDashboardRepository
{
    Task<DashboardStatsQueryResult> GetDashboardStatsAsync(Guid? storeId, DashboardTurnoverPeriodsUtc turnoverPeriods, CancellationToken cancellationToken = default);
    Task<List<CriticalStockQueryItem>> GetCriticalStockAlertsAsync(Guid? storeId, CancellationToken cancellationToken = default);
    Task<List<RecentMovementQueryItem>> GetRecentMovementsAsync(Guid? storeId, CancellationToken cancellationToken = default);
}
