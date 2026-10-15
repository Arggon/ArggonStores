using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class ReportsRepository : IReportsRepository
{
    private readonly PosDbContext _context;

    public ReportsRepository(PosDbContext context) => _context = context;

    public Task<List<ReportSaleRow>> GetCompletedSalesAsync(Guid storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        => _context.Sales.AsNoTracking()
            .Where(s => s.StoreId == storeId && s.Status == SaleStatus.Completed && s.CreatedAt >= fromUtc && s.CreatedAt < toUtc)
            .Select(s => new ReportSaleRow(s.CreatedAt, s.Total, s.PaymentMethod))
            .ToListAsync(ct);

    public Task<List<ReportProductRow>> GetTopProductsAsync(Guid storeId, DateTime fromUtc, DateTime toUtc, int take, CancellationToken ct = default)
        => _context.SaleItems.AsNoTracking()
            .Where(i => i.Sale.StoreId == storeId && i.Sale.Status == SaleStatus.Completed && i.Sale.CreatedAt >= fromUtc && i.Sale.CreatedAt < toUtc)
            .GroupBy(i => i.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Name = g.Max(i => i.ProductName),
                Quantity = g.Sum(i => i.Quantity),
                Revenue = g.Sum(i => i.LineTotal),
            })
            .OrderByDescending(x => x.Revenue)
            .Take(take)
            .Select(x => new ReportProductRow(x.ProductId, x.Name, x.Quantity, x.Revenue))
            .ToListAsync(ct);

    public Task<List<ReportShiftRow>> GetShiftsAsync(Guid storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
        => _context.CashShifts.AsNoTracking()
            .Where(s => s.StoreId == storeId && s.OpenedAt >= fromUtc && s.OpenedAt < toUtc)
            .OrderByDescending(s => s.OpenedAt)
            .Select(s => new ReportShiftRow(
                s.Id,
                s.Cashier != null ? (s.Cashier.FullName != "" ? s.Cashier.FullName : s.Cashier.Username) : "-",
                s.OpenedAt, s.ClosedAt, s.Status == CashShiftStatus.Open,
                s.OpeningBalance, s.ExpectedBalance, s.ClosingBalance, s.Difference))
            .ToListAsync(ct);

    public Task<List<ReportStockRow>> GetLowStockAsync(Guid storeId, int take, CancellationToken ct = default)
        => (from inv in _context.StoreInventories.AsNoTracking()
            join p in _context.Products.AsNoTracking() on inv.ProductId equals p.Id
            where inv.StoreId == storeId && p.IsActive && inv.Stock <= inv.MinStock
            orderby inv.Stock, p.Name
            select new ReportStockRow(p.Id, p.Name, inv.Stock, inv.MinStock))
            .Take(take)
            .ToListAsync(ct);

    public async Task<(int ActiveProducts, int OutOfStock, int LowStock)> GetStockCountsAsync(Guid storeId, CancellationToken ct = default)
    {
        var q = from inv in _context.StoreInventories.AsNoTracking()
                join p in _context.Products.AsNoTracking() on inv.ProductId equals p.Id
                where inv.StoreId == storeId && p.IsActive
                select inv;
        var active = await q.CountAsync(ct);
        var outOfStock = await q.CountAsync(i => i.Stock <= 0, ct);
        var low = await q.CountAsync(i => i.Stock > 0 && i.Stock <= i.MinStock, ct);
        return (active, outOfStock, low);
    }
}
