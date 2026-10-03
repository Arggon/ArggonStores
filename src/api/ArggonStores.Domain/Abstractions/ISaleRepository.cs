using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public interface ISaleRepository : IRepository<Sale>
{
    // Bounds are final UTC instants computed by the caller (SaleService
    // resolves the store-local day semantics): fromUtc is an inclusive lower
    // bound, toUtcExclusive the exclusive upper bound (null = unbounded side).
    Task<(List<Sale> Items, int TotalCount)> GetSalesPaginatedAsync(string? search, int page, int pageSize, DateTime? fromUtc, DateTime? toUtcExclusive, Guid? storeId, CancellationToken cancellationToken = default);
    Task<Sale?> GetByExternalIdAsync(Guid externalId, CancellationToken cancellationToken = default);
    Task<(int TotalSales, decimal TotalRevenue, decimal AverageTicket)> GetStatsAsync(Guid? storeId, CancellationToken cancellationToken = default);
    Task<List<Sale>> GetByStorePaginatedAsync(Guid storeId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<Sale?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<int> GetReceiptSequenceAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<int> GetDailyReceiptCountAsync(Guid storeId, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken = default);
    Task<(int TotalSales, decimal TotalRevenue, decimal AverageTicket)> GetStatsForPeriodAsync(Guid? storeId, DateTime from, DateTime to, CancellationToken cancellationToken = default);
    Task<List<(PaymentMethod Method, int Count, decimal Revenue)>> GetStatsByPaymentMethodForPeriodAsync(Guid? storeId, DateTime from, DateTime to, CancellationToken cancellationToken = default);
}
