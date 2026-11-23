namespace ArggonStores.Domain.Abstractions;






public interface IDashboardRepository
{
    Task<DashboardStatsQueryResult> GetDashboardStatsAsync(Guid? storeId, DashboardTurnoverPeriodsUtc turnoverPeriods, CancellationToken cancellationToken = default);
    Task<List<CriticalStockQueryItem>> GetCriticalStockAlertsAsync(Guid? storeId, CancellationToken cancellationToken = default);
    Task<List<RecentMovementQueryItem>> GetRecentMovementsAsync(Guid? storeId, CancellationToken cancellationToken = default);
}
