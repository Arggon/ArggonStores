using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ArggonStores.Application.Services;

public class SaleService
{
    private readonly PosDbContext _context;

    public SaleService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId)
    {
        var existingSale = await GetSaleByExternalIdAsync(request.ExternalId);
        if (existingSale is not null)
        {
            return new CreateSaleResult(existingSale, false);
        }

        var now = DateTime.UtcNow;
        var startOfDay = now.Date;
        var endOfDay = startOfDay.AddDays(1);

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _context.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        var inventoryQuery = _context.StoreInventories
            .AsNoTracking()
            .Where(si => productIds.Contains(si.ProductId));

        if (storeId != Guid.Empty)
        {
            inventoryQuery = inventoryQuery.Where(si => si.StoreId == storeId);
        }

        var availableStockByProduct = await inventoryQuery
            .GroupBy(si => si.ProductId)
            .Select(g => new { ProductId = g.Key, Stock = g.Sum(si => si.Stock) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Stock);

        var saleItems = new List<SaleItem>();
        decimal subtotal = 0m;
        decimal taxBase = 0m;

        foreach (var requestItem in request.Items)
        {
            if (requestItem.Quantity <= 0)
            {
                throw new InvalidOperationException("Quantity must be greater than zero.");
            }

            if (!products.TryGetValue(requestItem.ProductId, out var product) || !product.IsActive)
            {
                throw new InvalidOperationException("Product not found.");
            }

            var availableStock = availableStockByProduct.TryGetValue(product.Id, out var stock) ? stock : 0m;
            if (availableStock < requestItem.Quantity)
            {
                throw new InvalidOperationException("Insufficient stock.");
            }

            var lineTotal = RoundMoney(product.Price * requestItem.Quantity);
            subtotal += lineTotal;
            taxBase += lineTotal * product.TaxRate;

            saleItems.Add(new SaleItem
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                UnitPrice = product.Price,
                Quantity = requestItem.Quantity,
                TaxRate = product.TaxRate,
                LineTotal = lineTotal,
                Weight = product.UnitType == UnitType.Weight ? requestItem.Quantity : null
            });

            if (storeId != Guid.Empty)
            {
                var inventory = await _context.StoreInventories
                    .FirstOrDefaultAsync(si => si.StoreId == storeId && si.ProductId == product.Id);

                if (inventory is not null)
                {
                    inventory.Stock = Math.Max(0m, inventory.Stock - requestItem.Quantity);
                    inventory.UpdatedAt = now;
                }
            }
        }

        subtotal = RoundMoney(subtotal);
        var taxTotal = RoundMoney(taxBase);
        var total = RoundMoney(subtotal + taxTotal);

        if (request.CashTendered < total)
        {
            throw new InvalidOperationException("Cash tendered is insufficient.");
        }

        var receiptSequence = await _context.Sales.CountAsync(s => s.CreatedAt >= startOfDay && s.CreatedAt < endOfDay) + 1;
        var sale = new Sale
        {
            Id = Guid.NewGuid(),
            ExternalId = request.ExternalId,
            StoreId = storeId,
            ReceiptNumber = $"T001-{now:yyyyMMdd}-{receiptSequence:D4}",
            CashierId = cashierId,
            SubTotal = subtotal,
            TaxTotal = taxTotal,
            Total = total,
            CashTendered = RoundMoney(request.CashTendered),
            ChangeGiven = RoundMoney(request.CashTendered - total),
            Status = SaleStatus.Completed,
            CreatedAt = now,
            Items = saleItems
        };

        var supportsTransaction = _context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory";
        IDbContextTransaction? transaction = null;

        try
        {
            if (supportsTransaction)
            {
                transaction = await _context.Database.BeginTransactionAsync();
            }

            await _context.Sales.AddAsync(sale);
            await _context.SaveChangesAsync();

            if (transaction is not null)
            {
                await transaction.CommitAsync();
            }
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync();
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }

        var createdSale = await GetSaleByIdAsync(sale.Id)
            ?? throw new InvalidOperationException("Created sale could not be loaded.");

        return new CreateSaleResult(createdSale, true);
    }

    public async Task<PaginatedResponse<SaleResponse>> GetSalesAsync(
        string? search,
        int page,
        int pageSize,
        DateTime? fromDate,
        DateTime? toDate,
        Guid? storeId = null)
    {
        var query = _context.Sales
            .AsNoTracking()
            .Include(s => s.Items)
            .Where(s => s.Status != SaleStatus.PendingSync)
            .Where(s => storeId == null || s.StoreId == storeId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            query = query.Where(s => s.ReceiptNumber.ToLower().Contains(lower) 
                || (s.CashierName != null && s.CashierName.ToLower().Contains(lower)));
        }

        if (fromDate.HasValue)
        {
            var from = DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc);
            query = query.Where(s => s.CreatedAt >= from);
        }

        if (toDate.HasValue)
        {
            var to = DateTime.SpecifyKind(toDate.Value.Date.AddDays(1), DateTimeKind.Utc);
            query = query.Where(s => s.CreatedAt < to);
        }

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(s => s.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => MapSaleResponse(s))
            .ToListAsync();

        return new PaginatedResponse<SaleResponse>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    public async Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null)
    {
        var now = DateTime.UtcNow;
        var currentStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var prevMonthStart = currentStart.AddMonths(-1);
        var prevMonthEnd = prevMonthStart.AddDays(now.Day);

        var currentSales = await _context.Sales
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAt >= currentStart && s.CreatedAt < now)
            .Where(s => storeId == null || s.StoreId == storeId)
            .ToListAsync();
        var currentRevenue = currentSales.Sum(s => s.Total);
        var currentCount = currentSales.Count;
        var currentAvg = currentCount > 0 ? currentRevenue / currentCount : 0m;

        var prevSales = await _context.Sales
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAt >= prevMonthStart && s.CreatedAt < prevMonthEnd)
            .Where(s => storeId == null || s.StoreId == storeId)
            .ToListAsync();
        var prevRevenue = prevSales.Sum(s => s.Total);
        var prevCount = prevSales.Count;
        var prevAvg = prevCount > 0 ? prevRevenue / prevCount : 0m;

        decimal? revenueChange = prevRevenue > 0 ? ((currentRevenue - prevRevenue) / prevRevenue) * 100 : null;
        decimal? transactionChange = prevCount > 0 ? ((decimal)(currentCount - prevCount) / prevCount) * 100 : null;
        decimal? avgChange = prevAvg > 0 ? ((currentAvg - prevAvg) / prevAvg) * 100 : null;

        var lowStockCount = await _context.StoreInventories
            .CountAsync(si => (storeId == null || si.StoreId == storeId) && si.Stock > 0 && si.Stock < 10);

        return new SalesStatsResponse
        {
            TotalRevenue = currentRevenue,
            TransactionCount = currentCount,
            AverageSale = currentAvg,
            RevenueChangePercent = revenueChange,
            TransactionChangePercent = transactionChange,
            AvgSaleChangePercent = avgChange,
            LowStockCount = lowStockCount
        };
    }

    public async Task<SaleResponse?> GetSaleByIdAsync(Guid id)
    {
        var sale = await _context.Sales
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Cashier)
            .SingleOrDefaultAsync(s => s.Id == id);

        return sale is null ? null : MapSaleResponse(sale);
    }

    public async Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId)
    {
        var sale = await _context.Sales
            .AsNoTracking()
            .Include(s => s.Items)
            .Include(s => s.Cashier)
            .SingleOrDefaultAsync(s => s.ExternalId == externalId);

        return sale is null ? null : MapSaleResponse(sale);
    }

    public async Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId)
    {
        var now = DateTime.UtcNow;
        var startOfDay = now.Date;
        var endOfDay = startOfDay.AddDays(1);

        var receiptSequence = await _context.Sales.CountAsync(s => s.CreatedAt >= startOfDay && s.CreatedAt < endOfDay) + 1;

        var saleItems = order.Items.Select(item => new SaleItem
        {
            Id = Guid.NewGuid(),
            ProductId = item.ProductId,
            ProductName = item.ProductName,
            Barcode = item.Barcode,
            UnitPrice = item.UnitPrice,
            Quantity = item.Quantity,
            TaxRate = item.TaxRate,
            LineTotal = item.LineTotal
        }).ToList();

        Guid? cashierId = null;
        string? cashierName = null;
        
        if (!string.IsNullOrEmpty(processedByUserId) && Guid.TryParse(processedByUserId, out var parsedGuid))
        {
            cashierId = parsedGuid;
            cashierName = await _context.Users.Where(u => u.Id == parsedGuid).Select(u => u.FullName).FirstOrDefaultAsync();
        }

        var sale = new Sale
        {
            Id = Guid.NewGuid(),
            ExternalId = order.Id,
            StoreId = order.StoreId,
            ReceiptNumber = $"T001-{now:yyyyMMdd}-{receiptSequence:D4}",
            CashierId = cashierId,
            CashierName = cashierName ?? "Unknown",
            SubTotal = order.SubTotal,
            TaxTotal = order.TaxTotal,
            Total = order.Total,
            CashTendered = order.Total,
            ChangeGiven = 0,
            Status = SaleStatus.Completed,
            CreatedAt = now,
            Source = "Ecommerce",
            Items = saleItems
        };

        await _context.Sales.AddAsync(sale);
        await _context.SaveChangesAsync();

        return MapSaleResponse(sale);
    }

    private static SaleResponse MapSaleResponse(Sale sale)
    {
        return new SaleResponse
        {
            Id = sale.Id,
            ExternalId = sale.ExternalId,
            ReceiptNumber = sale.ReceiptNumber,
            Items = sale.Items
                .OrderBy(i => i.ProductName)
                .Select(i => new SaleItemResponse
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    TaxRate = i.TaxRate,
                    LineTotal = i.LineTotal
                })
                .ToList(),
            SubTotal = sale.SubTotal,
            TaxTotal = sale.TaxTotal,
            Total = sale.Total,
            CashTendered = sale.CashTendered,
            ChangeGiven = sale.ChangeGiven,
            CashierName = sale.CashierName ?? sale.Cashier?.FullName ?? "Unknown",
            Status = sale.Status.ToString(),
            CreatedAt = sale.CreatedAt,
            Source = sale.Source
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed record CreateSaleResult(SaleResponse Sale, bool Created);
