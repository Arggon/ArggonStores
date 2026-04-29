using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class DashboardService
{
    private readonly PosDbContext _db;

    public DashboardService(PosDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null)
    {
        if (storeId.HasValue)
        {
            var currentStoreId = storeId.Value;

            var totalSkuCount = await _db.StoreInventories
                .AsNoTracking()
                .Where(inventory => inventory.StoreId == currentStoreId)
                .CountAsync();

            var inventoryValue = await _db.StoreInventories
                .AsNoTracking()
                .Where(inventory => inventory.StoreId == currentStoreId)
                .Join(
                    _db.Products.AsNoTracking(),
                    inventory => inventory.ProductId,
                    product => product.Id,
                    (inventory, product) => new
                    {
                        inventory.Stock,
                        product.Price
                    })
                .Select(item => (decimal?)(item.Stock * item.Price))
                .SumAsync() ?? 0m;

            var lowStockCount = await _db.StoreInventories
                .AsNoTracking()
                .CountAsync(inventory => inventory.StoreId == currentStoreId && inventory.Stock > 0 && inventory.Stock < 10);

            var outOfStockCount = await _db.StoreInventories
                .AsNoTracking()
                .CountAsync(inventory => inventory.StoreId == currentStoreId && inventory.Stock == 0);

            var criticalStockAlerts = await _db.StoreInventories
                .AsNoTracking()
                .Where(inventory => inventory.StoreId == currentStoreId && inventory.Stock < 10)
                .Join(
                    _db.Products.AsNoTracking(),
                    inventory => inventory.ProductId,
                    product => product.Id,
                    (inventory, product) => new
                    {
                        inventory.ProductId,
                        ProductName = product.Name,
                        product.Barcode,
                        CurrentStock = inventory.Stock,
                        inventory.MinStock,
                        product.CategoryId
                    })
                .GroupJoin(
                    _db.Categories.AsNoTracking(),
                    item => item.CategoryId,
                    category => category.Id,
                    (item, categories) => new
                    {
                        item.ProductId,
                        item.ProductName,
                        item.Barcode,
                        item.CurrentStock,
                        item.MinStock,
                        CategoryName = categories.Select(category => category.Name).FirstOrDefault() ?? "Uncategorized"
                    })
                .OrderBy(item => item.CurrentStock)
                .Take(5)
                .Select(item => new CriticalStockAlertDto(
                    item.ProductId,
                    item.ProductName,
                    item.Barcode,
                    (int)decimal.Truncate(item.CurrentStock),
                    (int)decimal.Truncate(item.MinStock),
                    item.CategoryName))
                .ToListAsync();

            var inboundMovements = await _db.StockMovements
                .AsNoTracking()
                .Where(movement => movement.Type == MovementType.Inbound)
                .Join(
                    _db.StoreInventories.AsNoTracking().Where(inventory => inventory.StoreId == currentStoreId),
                    movement => movement.ProductId,
                    inventory => inventory.ProductId,
                    (movement, _) => movement)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .Select(movement => new RecentMovementDto(
                    movement.Id,
                    movement.Product.Name,
                    "Inbound",
                    movement.Quantity,
                    movement.CreatedAt,
                    movement.User.FullName))
                .ToListAsync();

            var outboundMovementData = await _db.SaleItems
                .AsNoTracking()
                .Where(saleItem => saleItem.Sale.StoreId == currentStoreId)
                .OrderByDescending(saleItem => saleItem.Sale.CreatedAt)
                .Take(10)
                .Select(saleItem => new RecentMovementDto(
                    saleItem.Id,
                    saleItem.ProductName,
                    "Outbound",
                    (int)decimal.Truncate(saleItem.Quantity),
                    saleItem.Sale.CreatedAt,
                    saleItem.Sale.CashierName ?? saleItem.Sale.Cashier!.FullName))
                .ToListAsync();

            var recentMovements = inboundMovements
                .Concat(outboundMovementData)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .ToList();

            var categoryTotals = await _db.StoreInventories
                .AsNoTracking()
                .Where(inventory => inventory.StoreId == currentStoreId)
                .Join(
                    _db.Products.AsNoTracking(),
                    inventory => inventory.ProductId,
                    product => product.Id,
                    (inventory, product) => new
                    {
                        inventory.Stock,
                        product.CategoryId
                    })
                .GroupJoin(
                    _db.Categories.AsNoTracking(),
                    item => item.CategoryId,
                    category => category.Id,
                    (item, categories) => new
                    {
                        item.Stock,
                        CategoryName = categories.Select(category => category.Name).FirstOrDefault() ?? "Uncategorized"
                    })
                .GroupBy(item => item.CategoryName)
                .Select(group => new
                {
                    CategoryName = group.Key,
                    TotalStock = group.Sum(item => item.Stock)
                })
                .OrderByDescending(group => group.TotalStock)
                .ToListAsync();

            var totalStock = categoryTotals.Sum(category => category.TotalStock);
            var stockByCategory = categoryTotals
                .Take(3)
                .Select(category => new CategoryStockDto(
                    category.CategoryName,
                    (int)decimal.Truncate(category.TotalStock),
                    totalStock > 0 ? decimal.Round((decimal)category.TotalStock / totalStock * 100m, 2) : 0m))
                .ToList();

            var otherStock = categoryTotals
                .Skip(3)
                .Sum(category => category.TotalStock);

            if (otherStock > 0)
            {
                stockByCategory.Add(new CategoryStockDto(
                    "Other",
                    (int)decimal.Truncate(otherStock),
                    totalStock > 0 ? decimal.Round((decimal)otherStock / totalStock * 100m, 2) : 0m));
            }

            var now = DateTime.UtcNow;
            var thirtyDaysAgo = now.AddDays(-30);
            var sixtyDaysAgo = now.AddDays(-60);

            var unitsSoldCurrentPeriod = await _db.SaleItems
                .AsNoTracking()
                .Where(saleItem => saleItem.Sale.StoreId == currentStoreId && saleItem.Sale.CreatedAt >= thirtyDaysAgo && saleItem.Sale.CreatedAt < now)
                .Select(saleItem => (double?)saleItem.Quantity)
                .SumAsync() ?? 0d;

            var unitsSoldPreviousPeriod = await _db.SaleItems
                .AsNoTracking()
                .Where(saleItem => saleItem.Sale.StoreId == currentStoreId && saleItem.Sale.CreatedAt >= sixtyDaysAgo && saleItem.Sale.CreatedAt < thirtyDaysAgo)
                .Select(saleItem => (double?)saleItem.Quantity)
                .SumAsync() ?? 0d;

            var averageInventory = await _db.StoreInventories
                .AsNoTracking()
                .Where(inventory => inventory.StoreId == currentStoreId)
                .Select(inventory => (double?)inventory.Stock)
                .SumAsync() ?? 0d;

            var turnoverRate = averageInventory > 0
                ? decimal.Round((decimal)(unitsSoldCurrentPeriod / averageInventory), 2)
                : 0m;

            var previousTurnoverRate = averageInventory > 0
                ? decimal.Round((decimal)(unitsSoldPreviousPeriod / averageInventory), 2)
                : 0m;

            var turnoverRateChange = decimal.Round(turnoverRate - previousTurnoverRate, 2);

            return new DashboardStatsResponse(
                totalSkuCount,
                inventoryValue,
                lowStockCount,
                outOfStockCount,
                criticalStockAlerts,
                recentMovements,
                stockByCategory,
                turnoverRate,
                turnoverRateChange);
        }

        else
        {
            var totalSkuCount = await _db.Products
                .AsNoTracking()
                .CountAsync(p => p.IsActive);

            var inventoryValue = await _db.StoreInventories
                .AsNoTracking()
                .Join(
                    _db.Products.AsNoTracking(),
                    inventory => inventory.ProductId,
                    product => product.Id,
                    (inventory, product) => new { inventory.Stock, product.Price })
                .Select(item => (decimal?)(item.Stock * item.Price))
                .SumAsync() ?? 0m;

            var lowStockCount = await _db.StoreInventories
                .AsNoTracking()
                .CountAsync(inventory => inventory.Stock > 0 && inventory.Stock <= 10);

            var outOfStockCount = await _db.StoreInventories
                .AsNoTracking()
                .CountAsync(inventory => inventory.Stock == 0);

            var criticalStockAlerts = (await _db.StoreInventories
                .AsNoTracking()
                .Where(inventory => inventory.Stock <= 10)
                .Join(
                    _db.Products.AsNoTracking().Include(p => p.Category),
                    inventory => inventory.ProductId,
                    product => product.Id,
                    (inventory, product) => new
                    {
                        product.Id,
                        product.Name,
                        product.Barcode,
                        CurrentStock = inventory.Stock,
                        MinStock = inventory.MinStock,
                        CategoryName = product.Category != null ? product.Category.Name : "Uncategorized"
                    })
                .OrderBy(item => item.CurrentStock)
                .Take(5)
                .ToListAsync())
                .Select(p => new CriticalStockAlertDto(
                    p.Id,
                    p.Name,
                    p.Barcode,
                    (int)decimal.Truncate(p.CurrentStock),
                    p.MinStock,
                    p.CategoryName))
                .ToList();

            var inboundMovements = await _db.StockMovements
                .AsNoTracking()
                .Where(sm => sm.Type == MovementType.Inbound)
                .OrderByDescending(sm => sm.CreatedAt)
                .Take(10)
                .Select(sm => new RecentMovementDto(
                    sm.Id,
                    sm.Product.Name,
                    "Inbound",
                    sm.Quantity,
                    sm.CreatedAt,
                    sm.User.FullName))
                .ToListAsync();

            var outboundMovementData = await _db.SaleItems
                .AsNoTracking()
                .Join(
                    _db.Products.AsNoTracking(),
                    saleItem => saleItem.ProductId,
                    product => product.Id,
                    (saleItem, product) => new
                    {
                        saleItem.Id,
                        ProductName = product.Name,
                        saleItem.Quantity,
                        CreatedAt = saleItem.Sale.CreatedAt,
                        UserName = saleItem.Sale.CashierName ?? saleItem.Sale.Cashier!.FullName
                    })
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .ToListAsync();

            var recentMovements = inboundMovements
                .Concat(outboundMovementData.Select(movement => new RecentMovementDto(
                    movement.Id,
                    movement.ProductName,
                    "Outbound",
                    (int)decimal.Truncate(movement.Quantity),
                    movement.CreatedAt,
                    movement.UserName)))
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .ToList();

            var categoryTotals = await _db.StoreInventories
                .AsNoTracking()
                .Join(
                    _db.Products.AsNoTracking().Include(p => p.Category),
                    inventory => inventory.ProductId,
                    product => product.Id,
                    (inventory, product) => new
                    {
                        inventory.Stock,
                        CategoryName = product.Category != null ? product.Category.Name : "Uncategorized"
                    })
                .GroupBy(p => p.CategoryName)
                .Select(group => new
                {
                    CategoryName = group.Key,
                    TotalStock = group.Sum(product => product.Stock)
                })
                .OrderByDescending(group => group.TotalStock)
                .ToListAsync();

            var totalStock = categoryTotals.Sum(category => category.TotalStock);
            var stockByCategory = categoryTotals
                .Take(3)
                .Select(category => new CategoryStockDto(
                    category.CategoryName,
                    (int)decimal.Truncate(category.TotalStock),
                    totalStock > 0 ? decimal.Round((category.TotalStock / totalStock) * 100m, 2) : 0m))
                .ToList();

            var otherStock = categoryTotals
                .Skip(3)
                .Sum(category => category.TotalStock);

            if (otherStock > 0)
            {
                stockByCategory.Add(new CategoryStockDto(
                    "Other",
                    (int)decimal.Truncate(otherStock),
                    totalStock > 0 ? decimal.Round((otherStock / totalStock) * 100m, 2) : 0m));
            }

            var now = DateTime.UtcNow;
            var thirtyDaysAgo = now.AddDays(-30);
            var sixtyDaysAgo = now.AddDays(-60);

            var unitsSoldCurrentPeriod = await _db.SaleItems
                .AsNoTracking()
                .Where(si => si.Sale.CreatedAt >= thirtyDaysAgo && si.Sale.CreatedAt < now)
                .Select(si => (double?)si.Quantity)
                .SumAsync() ?? 0d;

            var unitsSoldPreviousPeriod = await _db.SaleItems
                .AsNoTracking()
                .Where(si => si.Sale.CreatedAt >= sixtyDaysAgo && si.Sale.CreatedAt < thirtyDaysAgo)
                .Select(si => (double?)si.Quantity)
                .SumAsync() ?? 0d;

            var averageInventory = await _db.StoreInventories
                .AsNoTracking()
                .Select(p => (double?)p.Stock)
                .SumAsync() ?? 0d;

            var turnoverRate = averageInventory > 0
                ? decimal.Round((decimal)(unitsSoldCurrentPeriod / averageInventory), 2)
                : 0m;

            var previousTurnoverRate = averageInventory > 0
                ? decimal.Round((decimal)(unitsSoldPreviousPeriod / averageInventory), 2)
                : 0m;

            var turnoverRateChange = decimal.Round(turnoverRate - previousTurnoverRate, 2);

            return new DashboardStatsResponse(
                totalSkuCount,
                inventoryValue,
                lowStockCount,
                outOfStockCount,
                criticalStockAlerts,
                recentMovements,
                stockByCategory,
                turnoverRate,
                turnoverRateChange);
        }
    }
}
