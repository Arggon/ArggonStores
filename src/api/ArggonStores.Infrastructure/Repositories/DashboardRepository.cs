using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class DashboardRepository : IDashboardRepository
{
    private readonly PosDbContext _context;

    public DashboardRepository(PosDbContext context)
    {
        _context = context;
    }

    // Turnover windows arrive as final UTC instants from the caller
    // (DashboardService): anchored at store-local midnights when the store has
    // a configured timezone, otherwise the rolling now−30d/−60d instants.
    public async Task<DashboardStatsQueryResult> GetDashboardStatsAsync(Guid? storeId, DashboardTurnoverPeriodsUtc turnoverPeriods, CancellationToken cancellationToken = default)
    {
        IQueryable<StoreInventory> inventoryQuery = _context.StoreInventories.AsNoTracking();
        if (storeId.HasValue)
            inventoryQuery = inventoryQuery.Where(si => si.StoreId == storeId.Value);

        var inventoryValue = await (
            from si in inventoryQuery
            join price in _context.StoreProductPrices
                on new { si.StoreId, si.ProductId } equals new { price.StoreId, price.ProductId }
            select si.Stock * price.Price)
            .SumAsync(cancellationToken);

        var lowStockCount = storeId.HasValue
            ? await inventoryQuery.CountAsync(si => si.Stock > 0 && si.Stock < 10, cancellationToken)
            : await inventoryQuery.CountAsync(si => si.Stock > 0 && si.Stock <= 10, cancellationToken);

        var outOfStockCount = await inventoryQuery.CountAsync(si => si.Stock == 0, cancellationToken);

        var totalStock = await inventoryQuery.SumAsync(si => si.Stock, cancellationToken);

        var totalSkuCount = storeId.HasValue
            ? await inventoryQuery.CountAsync(cancellationToken)
            : await _context.Products.CountAsync(p => p.IsActive, cancellationToken);

        var stockByCategory = await (
            from si in inventoryQuery
            join p in _context.Products on si.ProductId equals p.Id
            join c in _context.Categories on p.CategoryId equals c.Id
            group new { si.Stock, c.Name } by c.Name into g
            select new CategoryStockQueryItem
            {
                CategoryName = g.Key,
                TotalStock = g.Sum(x => x.Stock)
            })
            .OrderByDescending(x => x.TotalStock)
            .ToListAsync(cancellationToken);

        var unitsSoldCurrentPeriod = await SumUnitsSoldAsync(storeId, turnoverPeriods.CurrentFromUtc, turnoverPeriods.NowUtc, cancellationToken);
        var unitsSoldPreviousPeriod = await SumUnitsSoldAsync(storeId, turnoverPeriods.PreviousFromUtc, turnoverPeriods.CurrentFromUtc, cancellationToken);
        return new DashboardStatsQueryResult
        {
            TotalSkuCount = totalSkuCount,
            InventoryValue = inventoryValue,
            LowStockCount = lowStockCount,
            OutOfStockCount = outOfStockCount,
            UnitsSoldCurrentPeriod = unitsSoldCurrentPeriod,
            UnitsSoldPreviousPeriod = unitsSoldPreviousPeriod,
            TotalStock = totalStock,
            StockByCategory = stockByCategory
        };
    }

    public async Task<List<CriticalStockQueryItem>> GetCriticalStockAlertsAsync(Guid? storeId, CancellationToken cancellationToken = default)
    {
        IQueryable<StoreInventory> inventoryQuery = _context.StoreInventories.AsNoTracking();
        if (storeId.HasValue)
            inventoryQuery = inventoryQuery.Where(si => si.StoreId == storeId.Value && si.Stock < 10);
        else
            inventoryQuery = inventoryQuery.Where(si => si.Stock <= 10);

        return await (
            from si in inventoryQuery
            join p in _context.Products on si.ProductId equals p.Id
            join c in _context.Categories on p.CategoryId equals c.Id
            select new CriticalStockQueryItem
            {
                ProductId = si.ProductId,
                ProductName = p.Name,
                Barcode = p.Barcode,
                CurrentStock = si.Stock,
                MinStock = si.MinStock,
                CategoryName = c.Name
            })
            .OrderBy(x => x.CurrentStock)
            .ThenBy(x => x.ProductId)
            .Take(10)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<RecentMovementQueryItem>> GetRecentMovementsAsync(Guid? storeId, CancellationToken cancellationToken = default)
    {
        IQueryable<StockMovement> movementQuery = _context.StockMovements.AsNoTracking();
        if (storeId.HasValue)
            movementQuery = movementQuery.Where(m => m.StoreId == storeId.Value);

        movementQuery = movementQuery.Where(m => m.Type == MovementType.Inbound || m.Type == MovementType.Outbound);

        return await (
            from m in movementQuery
            join p in _context.Products on m.ProductId equals p.Id
            join u in _context.Users on m.UserId equals u.Id into userJoin
            from u in userJoin.DefaultIfEmpty()
            select new RecentMovementQueryItem
            {
                Id = m.Id,
                ProductName = p.Name,
                Type = m.Type == MovementType.Inbound ? "Inbound" : "Outbound",
                Quantity = m.Quantity,
                CreatedAt = m.CreatedAt,
                UserName = u == null ? "System" : u.FullName
            })
            .OrderByDescending(x => x.CreatedAt)
            .Take(10)
            .ToListAsync(cancellationToken);
    }

    private async Task<double> SumUnitsSoldAsync(Guid? storeId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken)
    {
        IQueryable<Sale> saleQuery = _context.Sales.AsNoTracking();
        if (storeId.HasValue)
            saleQuery = saleQuery.Where(s => s.StoreId == storeId.Value);

        var sum = await (
            from s in saleQuery
            join si in _context.SaleItems on s.Id equals si.SaleId
            where s.CreatedAt >= fromDate && s.CreatedAt < toDate
            select si.Quantity)
            .SumAsync(cancellationToken);

        return (double)sum;
    }
}
