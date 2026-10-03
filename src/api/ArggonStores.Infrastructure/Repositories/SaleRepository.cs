using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class SaleRepository : Repository<Sale>, ISaleRepository
{
    public SaleRepository(PosDbContext context) : base(context)
    {
    }

    // Bounds arrive as final UTC instants: the caller (SaleService) owns the
    // day semantics — Hasta is pre-expanded to the exclusive start of the
    // following day, store-local when the store has a configured timezone,
    // otherwise the UTC calendar day (spec sales-history-date-range-143).
    public async Task<(List<Sale> Items, int TotalCount)> GetSalesPaginatedAsync(
        string? search, int page, int pageSize, DateTime? fromUtc, DateTime? toUtcExclusive, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var query = _context.Sales
            .AsNoTracking()
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(s => s.StoreId == storeId.Value);

        if (fromUtc.HasValue)
            query = query.Where(s => s.CreatedAt >= fromUtc.Value);

        if (toUtcExclusive.HasValue)
            query = query.Where(s => s.CreatedAt < toUtcExclusive.Value);

        query = query.Where(s => s.Status != SaleStatus.PendingSync);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(s => s.ReceiptNumber.ToLower().Contains(search.ToLower()) || s.ExternalId.ToString().Contains(search));

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(s => s.CreatedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<Sale?> GetByExternalIdAsync(Guid externalId, CancellationToken cancellationToken = default)
    {
        return await _context.Sales
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.ExternalId == externalId, cancellationToken);
    }

    public async Task<(int TotalSales, decimal TotalRevenue, decimal AverageTicket)> GetStatsAsync(Guid? storeId, CancellationToken cancellationToken = default)
    {
        var query = _context.Sales
            .AsNoTracking();

        if (storeId.HasValue)
            query = query.Where(s => s.StoreId == storeId.Value);

        var stats = await query
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalSales = g.Count(),
                TotalRevenue = g.Sum(s => s.Total),
                AverageTicket = g.Average(s => s.Total)
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (stats == null)
            return (0, 0m, 0m);

        return (stats.TotalSales, stats.TotalRevenue, stats.AverageTicket);
    }

    public async Task<List<Sale>> GetByStorePaginatedAsync(Guid storeId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        return await _context.Sales
            .AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.CreatedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<Sale?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Sales
            .AsNoTracking()
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<int> GetReceiptSequenceAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.Sales
            .Where(s => s.StoreId == storeId)
            .CountAsync(cancellationToken) + 1;
    }

    // Counts sales in [fromUtc, toUtcExclusive). Callers pass the UTC instants
    // bounding the store-local receipt calendar day so the sequence bucket
    // matches the store-local date segment of the receipt number.
    public async Task<int> GetDailyReceiptCountAsync(Guid storeId, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken = default)
    {
        var startOfDay = EnsureUtc(fromUtc);
        var endOfDay = EnsureUtc(toUtcExclusive);
        return await _context.Sales
            .AsNoTracking()
            .Where(s => s.StoreId == storeId && s.CreatedAt >= startOfDay && s.CreatedAt < endOfDay)
            .CountAsync(cancellationToken);
    }

    public async Task<(int TotalSales, decimal TotalRevenue, decimal AverageTicket)> GetStatsForPeriodAsync(
        Guid? storeId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var query = _context.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAt >= from && s.CreatedAt < to);

        if (storeId.HasValue)
            query = query.Where(s => s.StoreId == storeId.Value);

        var stats = await query
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalSales = g.Count(),
                TotalRevenue = g.Sum(s => s.Total),
                AverageTicket = g.Average(s => s.Total)
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (stats == null)
            return (0, 0m, 0m);

        return (stats.TotalSales, stats.TotalRevenue, stats.AverageTicket);
    }

    public async Task<List<(PaymentMethod Method, int Count, decimal Revenue)>> GetStatsByPaymentMethodForPeriodAsync(
        Guid? storeId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var query = _context.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAt >= from && s.CreatedAt < to);

        if (storeId.HasValue)
            query = query.Where(s => s.StoreId == storeId.Value);

        return await query
            .GroupBy(s => s.PaymentMethod)
            .Select(g => new ValueTuple<PaymentMethod, int, decimal>(g.Key, g.Count(), g.Sum(s => s.Total)))
            .ToListAsync(cancellationToken);
    }

    private static DateTime EnsureUtc(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
            return value;
        if (value.Kind == DateTimeKind.Local)
            return value.ToUniversalTime();
        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}
