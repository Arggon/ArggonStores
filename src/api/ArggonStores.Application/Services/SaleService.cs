using ArggonStores.Application.Abstractions;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Services;

public class SaleService : ISaleService
{
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserRepository _userRepository;
    private readonly IProductRepository _productRepository;

    public SaleService(
        ISaleRepository saleRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStockMovementRepository stockMovementRepository,
        IStoreProductPriceResolver priceResolver,
        IUnitOfWork unitOfWork,
        IUserRepository userRepository,
        IProductRepository productRepository)
    {
        _saleRepository = saleRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _stockMovementRepository = stockMovementRepository;
        _priceResolver = priceResolver;
        _unitOfWork = unitOfWork;
        _userRepository = userRepository;
        _productRepository = productRepository;
    }

    public async Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId)
    {
        var existingSale = await GetSaleByExternalIdAsync(request.ExternalId);
        if (existingSale is not null)
        {
            return new CreateSaleResult(existingSale, false);
        }

        Sale? sale = null;

        try
        {
            var now = DateTime.UtcNow;
            var startOfDay = now.Date;
            var endOfDay = startOfDay.AddDays(1);

            var user = await _userRepository.GetByIdAsync(cashierId);
            var cashierName = user?.FullName ?? "Unknown";

            var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
            var allProducts = await _productRepository.GetAllAsync();
            var products = allProducts.Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);

            var resolvedPrices = storeId != Guid.Empty
                ? await _priceResolver.GetPricesAsync(productIds, storeId)
                : new Dictionary<Guid, decimal>();

            decimal GetProductPrice(Guid productId)
            {
                if (resolvedPrices.TryGetValue(productId, out var resolvedPrice))
                    return resolvedPrice;
                if (products.TryGetValue(productId, out var product))
                    return product.Price;
                return 0m;
            }

            List<StoreInventory> inventories;
            if (storeId != Guid.Empty)
            {
                inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId, productIds);
            }
            else
            {
                var allInventories = await _storeInventoryRepository.GetAllAsync();
                inventories = allInventories.Where(si => productIds.Contains(si.ProductId)).ToList();
            }

            var allSales = await _saleRepository.GetAllAsync();
            var receiptSequence = allSales.Count(s => s.CreatedAt >= startOfDay && s.CreatedAt < endOfDay) + 1;
            var receiptNumber = $"T001-{now:yyyyMMdd}-{receiptSequence:D4}";

            var saleItems = new List<SaleItem>();
            decimal subtotal = 0m;
            decimal taxBase = 0m;
            var modifiedInventories = new List<StoreInventory>();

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

                if (storeId != Guid.Empty)
                {
                    var inventory = inventories.FirstOrDefault(si => si.StoreId == storeId && si.ProductId == product.Id);
                    var availableStock = inventory?.Stock ?? 0m;

                    if (availableStock < requestItem.Quantity)
                    {
                        throw new InvalidOperationException("Insufficient stock.");
                    }
                }
                else
                {
                    var availableStock = inventories
                        .Where(si => si.ProductId == product.Id)
                        .Sum(si => si.Stock);

                    if (availableStock < requestItem.Quantity)
                    {
                        throw new InvalidOperationException("Insufficient stock.");
                    }
                }

                var unitPrice = GetProductPrice(product.Id);
                var lineTotal = RoundMoney(unitPrice * requestItem.Quantity);
                subtotal += lineTotal;
                taxBase += lineTotal * product.TaxRate;

                saleItems.Add(new SaleItem
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Barcode = product.Barcode,
                    UnitPrice = unitPrice,
                    Quantity = requestItem.Quantity,
                    TaxRate = product.TaxRate,
                    LineTotal = lineTotal,
                    Weight = product.UnitType == UnitType.Weight ? requestItem.Quantity : null
                });

                if (storeId != Guid.Empty)
                {
                    var inventory = inventories.First(si => si.StoreId == storeId && si.ProductId == product.Id);
                    inventory.Stock = Math.Max(0m, inventory.Stock - requestItem.Quantity);
                    inventory.UpdatedAt = now;
                    modifiedInventories.Add(inventory);

                    await _stockMovementRepository.AddAsync(new StockMovement
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id,
                        StoreId = storeId,
                        Quantity = requestItem.Quantity,
                        Type = MovementType.Outbound,
                        CreatedAt = now,
                        UserId = cashierId,
                        Notes = $"POS Sale {receiptNumber}"
                    });
                }
            }

            subtotal = RoundMoney(subtotal);
            var taxTotal = RoundMoney(taxBase);
            var total = RoundMoney(subtotal + taxTotal);

            var isCashPayment = request.PaymentMethod is null or "cash";
            if (isCashPayment && request.CashTendered < total)
            {
                throw new InvalidOperationException("Cash tendered is insufficient.");
            }

            sale = new Sale
            {
                Id = Guid.NewGuid(),
                ExternalId = request.ExternalId,
                StoreId = storeId,
                ReceiptNumber = receiptNumber,
                CashierId = cashierId,
                CashierName = cashierName,
                SubTotal = subtotal,
                TaxTotal = taxTotal,
                Total = total,
                CashTendered = RoundMoney(request.CashTendered),
                ChangeGiven = isCashPayment ? RoundMoney(request.CashTendered - total) : 0,
                Status = SaleStatus.Completed,
                CreatedAt = now,
                PaymentMethod = request.PaymentMethod ?? (isCashPayment ? "cash" : null),
                Items = saleItems
            };

            await _saleRepository.AddAsync(sale);
            foreach (var inv in modifiedInventories)
            {
                _storeInventoryRepository.Update(inv);
            }
            await _unitOfWork.SaveChangesAsync();
        }
        catch (Exception ex) when (ex.GetType().Name == "DbUpdateConcurrencyException")
        {
            throw new InvalidOperationException("The product stock was modified by another transaction. Please try again.");
        }

        var createdSale = await GetSaleByIdAsync(sale!.Id)
            ?? throw new InvalidOperationException("Created sale could not be loaded.");

        return new CreateSaleResult(createdSale, true);
    }

    public async Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId)
    {
        var now = DateTime.UtcNow;

        try
        {
            var sale = await _saleRepository.GetWithItemsAsync(saleId);

            if (sale is null)
            {
                throw new InvalidOperationException("Sale not found.");
            }

            if (sale.Status != SaleStatus.Completed)
            {
                throw new InvalidOperationException("Only completed sales can be voided.");
            }

            sale.Status = SaleStatus.Voided;

            foreach (var item in sale.Items)
            {
                if (sale.StoreId.HasValue && sale.StoreId.Value != Guid.Empty)
                {
                    var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(sale.StoreId.Value, item.ProductId);

                    if (inventory is not null)
                    {
                        inventory.Stock += item.Quantity;
                        inventory.UpdatedAt = now;
                        _storeInventoryRepository.Update(inventory);

                        await _stockMovementRepository.AddAsync(new StockMovement
                        {
                            Id = Guid.NewGuid(),
                            ProductId = item.ProductId,
                            StoreId = sale.StoreId.Value,
                            Quantity = item.Quantity,
                            Type = MovementType.Inbound,
                            CreatedAt = now,
                            UserId = userId,
                            Notes = $"POS Sale voided: {sale.ReceiptNumber}"
                        });
                    }
                }
            }

            _saleRepository.Update(sale);
            await _unitOfWork.SaveChangesAsync();

            return MapSaleResponse(sale);
        }
        catch (Exception ex) when (ex.GetType().Name == "DbUpdateConcurrencyException")
        {
            throw new InvalidOperationException("The product stock was modified by another transaction. Please try again.");
        }
    }

    public async Task<PaginatedResponse<SaleResponse>> GetSalesAsync(
        string? search,
        int page,
        int pageSize,
        DateTime? fromDate,
        DateTime? toDate,
        Guid? storeId = null)
    {
        var (items, total) = await _saleRepository.GetSalesPaginatedAsync(
            search, page, pageSize, fromDate, toDate, storeId);

        return new PaginatedResponse<SaleResponse>
        {
            Items = items.Select(MapSaleResponse).ToList(),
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

        var allSales = await _saleRepository.GetAllAsync();
        var currentSales = allSales
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAt >= currentStart && s.CreatedAt < now)
            .Where(s => storeId == null || s.StoreId == storeId)
            .ToList();
        var currentRevenue = currentSales.Sum(s => s.Total);
        var currentCount = currentSales.Count;
        var currentAvg = currentCount > 0 ? currentRevenue / currentCount : 0m;

        var prevSales = allSales
            .Where(s => s.Status == SaleStatus.Completed && s.CreatedAt >= prevMonthStart && s.CreatedAt < prevMonthEnd)
            .Where(s => storeId == null || s.StoreId == storeId)
            .ToList();
        var prevRevenue = prevSales.Sum(s => s.Total);
        var prevCount = prevSales.Count;
        var prevAvg = prevCount > 0 ? prevRevenue / prevCount : 0m;

        decimal? revenueChange = prevRevenue > 0 ? ((currentRevenue - prevRevenue) / prevRevenue) * 100 : null;
        decimal? transactionChange = prevCount > 0 ? ((decimal)(currentCount - prevCount) / prevCount) * 100 : null;
        decimal? avgChange = prevAvg > 0 ? ((currentAvg - prevAvg) / prevAvg) * 100 : null;

        var lowStockItems = await _storeInventoryRepository.GetLowStockAsync(storeId, 10);
        var lowStockCount = lowStockItems.Count(si => si.Stock > 0);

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
        var sale = await _saleRepository.GetWithItemsAsync(id);
        return sale is null ? null : MapSaleResponse(sale);
    }

    public async Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId)
    {
        var sale = await _saleRepository.GetByExternalIdAsync(externalId);
        if (sale is null) return null;
        var saleWithItems = await _saleRepository.GetWithItemsAsync(sale.Id);
        return saleWithItems is null ? null : MapSaleResponse(saleWithItems);
    }

    public async Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId)
    {
        try
        {
            var now = DateTime.UtcNow;
            var startOfDay = now.Date;
            var endOfDay = startOfDay.AddDays(1);

            var allSales = await _saleRepository.GetAllAsync();
            var receiptSequence = allSales.Count(s => s.CreatedAt >= startOfDay && s.CreatedAt < endOfDay) + 1;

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
            var stockMovementStoreId = order.StoreId;

            if (!string.IsNullOrEmpty(processedByUserId) && Guid.TryParse(processedByUserId, out var parsedGuid))
            {
                cashierId = parsedGuid;
                var user = await _userRepository.GetByIdAsync(parsedGuid);
                cashierName = user?.FullName;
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
                CashTendered = 0,
                ChangeGiven = 0,
                Status = SaleStatus.Completed,
                CreatedAt = now,
                Source = "Ecommerce",
                PaymentMethod = "MercadoPago",
                Items = saleItems
            };

            await _saleRepository.AddAsync(sale);

            foreach (var item in order.Items)
            {
                await _stockMovementRepository.AddAsync(new StockMovement
                {
                    Id = Guid.NewGuid(),
                    ProductId = item.ProductId,
                    StoreId = stockMovementStoreId,
                    Quantity = item.Quantity,
                    Type = MovementType.Outbound,
                    CreatedAt = now,
                    UserId = cashierId,
                    Notes = $"Ecommerce Order {order.OrderToken}"
                });
            }

            await _unitOfWork.SaveChangesAsync();

            return MapSaleResponse(sale);
        }
        catch
        {
            throw;
        }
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
                    Weight = i.Weight,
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
            Source = sale.Source,
            PaymentMethod = sale.PaymentMethod,
            StoreId = sale.StoreId
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed record CreateSaleResult(SaleResponse Sale, bool Created);
