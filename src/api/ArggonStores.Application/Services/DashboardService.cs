using ArggonStores.Application.Abstractions;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Services;

public class DashboardService : IDashboardService
{
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUserRepository _userRepository;
    private readonly ISaleItemRepository _saleItemRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;

    public DashboardService(
        ISaleRepository saleRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IOrderRepository orderRepository,
        IStoreRepository storeRepository,
        IStockMovementRepository stockMovementRepository,
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        IUserRepository userRepository,
        ISaleItemRepository saleItemRepository,
        IStoreProductPriceRepository storeProductPriceRepository)
    {
        _saleRepository = saleRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _orderRepository = orderRepository;
        _storeRepository = storeRepository;
        _stockMovementRepository = stockMovementRepository;
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _userRepository = userRepository;
        _saleItemRepository = saleItemRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
    }

    public async Task<DashboardStatsResponse> GetStatsAsync(Guid? storeId = null)
    {
        var allInventories = await _storeInventoryRepository.GetAllAsync();
        var allProducts = await _productRepository.GetAllAsync();
        var allCategories = await _categoryRepository.GetAllAsync();
        var allStockMovements = await _stockMovementRepository.GetAllAsync();
        var allSales = await _saleRepository.GetAllAsync();
        var allSaleItems = await _saleItemRepository.GetAllAsync();
        var allUsers = await _userRepository.GetAllAsync();

        var activeProducts = allProducts.Where(p => p.IsActive).ToList();
        var categoryLookup = allCategories.ToDictionary(c => c.Id, c => c.Name);

        if (storeId.HasValue)
        {
            var currentStoreId = storeId.Value;

            var storeInventories = allInventories
                .Where(inventory => inventory.StoreId == currentStoreId)
                .ToList();

            var totalSkuCount = storeInventories.Count;

            var inventoryItems = storeInventories
                .Select(inventory => new { inventory.ProductId, inventory.Stock })
                .ToList();

            var inventoryProductIds = inventoryItems.Select(i => i.ProductId).ToList();

            var allStorePrices = await _storeProductPriceRepository.GetAllAsync();
            var storePrices = allStorePrices
                .Where(sp => sp.StoreId == currentStoreId && inventoryProductIds.Contains(sp.ProductId))
                .ToDictionary(sp => sp.ProductId, sp => sp.Price);

            var inventoryValue = inventoryItems
                .Sum(item =>
                {
                    var basePrice = activeProducts.FirstOrDefault(p => p.Id == item.ProductId)?.Price ?? 0m;
                    var price = storePrices.TryGetValue(item.ProductId, out var sp) ? sp : basePrice;
                    return item.Stock * price;
                });

            var lowStockCount = storeInventories
                .Count(inventory => inventory.Stock > 0 && inventory.Stock < 10);

            var outOfStockCount = storeInventories
                .Count(inventory => inventory.Stock == 0);

            var criticalStockAlerts = storeInventories
                .Where(inventory => inventory.Stock < 10)
                .Select(inventory =>
                {
                    var product = activeProducts.FirstOrDefault(p => p.Id == inventory.ProductId);
                    var categoryName = product != null && categoryLookup.TryGetValue(product.CategoryId, out var cn) ? cn : "Uncategorized";
                    return new
                    {
                        inventory.ProductId,
                        ProductName = product?.Name ?? "",
                        product?.Barcode,
                        CurrentStock = inventory.Stock,
                        inventory.MinStock,
                        CategoryName = categoryName
                    };
                })
                .OrderBy(item => item.CurrentStock)
                .Take(10)
                .Select(item => new CriticalStockAlertDto(
                    item.ProductId,
                    item.ProductName,
                    item.Barcode ?? "",
                    (int)decimal.Truncate(item.CurrentStock),
                    item.MinStock,
                    item.CategoryName))
                .ToList();

            var inboundMovements = allStockMovements
                .Where(movement => movement.StoreId == currentStoreId && movement.Type == MovementType.Inbound)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .Select(movement => new RecentMovementDto(
                    movement.Id,
                    activeProducts.FirstOrDefault(p => p.Id == movement.ProductId)?.Name ?? "",
                    "Inbound",
                    movement.Quantity,
                    movement.CreatedAt,
                    movement.UserId.HasValue ? allUsers.FirstOrDefault(u => u.Id == movement.UserId.Value)?.FullName ?? "System" : "System"))
                .ToList();

            var outboundMovementData = allStockMovements
                .Where(movement => movement.StoreId == currentStoreId && movement.Type == MovementType.Outbound)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .Select(movement => new RecentMovementDto(
                    movement.Id,
                    activeProducts.FirstOrDefault(p => p.Id == movement.ProductId)?.Name ?? "",
                    "Outbound",
                    movement.Quantity,
                    movement.CreatedAt,
                    movement.UserId.HasValue ? allUsers.FirstOrDefault(u => u.Id == movement.UserId.Value)?.FullName ?? "System" : "System"))
                .ToList();

            var recentMovements = inboundMovements
                .Concat(outboundMovementData)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .ToList();

            var categoryTotals = storeInventories
                .Select(inventory =>
                {
                    var product = activeProducts.FirstOrDefault(p => p.Id == inventory.ProductId);
                    var categoryName = product != null && categoryLookup.TryGetValue(product.CategoryId, out var cn) ? cn : "Uncategorized";
                    return new
                    {
                        inventory.Stock,
                        CategoryName = categoryName
                    };
                })
                .GroupBy(item => item.CategoryName)
                .Select(group => new
                {
                    CategoryName = group.Key,
                    TotalStock = group.Sum(item => item.Stock)
                })
                .OrderByDescending(group => group.TotalStock)
                .ToList();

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

            var currentPeriodSaleIds = allSales
                .Where(s => s.StoreId == currentStoreId && s.CreatedAt >= thirtyDaysAgo && s.CreatedAt < now)
                .Select(s => s.Id)
                .ToHashSet();

            var previousPeriodSaleIds = allSales
                .Where(s => s.StoreId == currentStoreId && s.CreatedAt >= sixtyDaysAgo && s.CreatedAt < thirtyDaysAgo)
                .Select(s => s.Id)
                .ToHashSet();

            var unitsSoldCurrentPeriod = allSaleItems
                .Where(si => currentPeriodSaleIds.Contains(si.SaleId))
                .Sum(si => (double)si.Quantity);

            var unitsSoldPreviousPeriod = allSaleItems
                .Where(si => previousPeriodSaleIds.Contains(si.SaleId))
                .Sum(si => (double)si.Quantity);

            var averageInventory = (double)storeInventories.Sum(inventory => inventory.Stock);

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
            var totalSkuCount = activeProducts.Count;

            var inventoryValue = allInventories
                .Select(inventory =>
                {
                    var product = activeProducts.FirstOrDefault(p => p.Id == inventory.ProductId);
                    return inventory.Stock * (product?.Price ?? 0m);
                })
                .Sum();

            var lowStockCount = allInventories
                .Count(inventory => inventory.Stock > 0 && inventory.Stock <= 10);

            var outOfStockCount = allInventories
                .Count(inventory => inventory.Stock == 0);

            var criticalStockAlerts = allInventories
                .Where(inventory => inventory.Stock <= 10)
                .Select(inventory =>
                {
                    var product = activeProducts.FirstOrDefault(p => p.Id == inventory.ProductId);
                    var categoryName = product != null && categoryLookup.TryGetValue(product.CategoryId, out var cn) ? cn : "Uncategorized";
                    return new CriticalStockAlertDto(
                        inventory.ProductId,
                        product?.Name ?? "",
                        product?.Barcode ?? "",
                        (int)decimal.Truncate(inventory.Stock),
                        inventory.MinStock,
                        categoryName);
                })
                .OrderBy(item => item.CurrentStock)
                .Take(10)
                .ToList();

            var inboundMovements = allStockMovements
                .Where(sm => sm.Type == MovementType.Inbound)
                .OrderByDescending(sm => sm.CreatedAt)
                .Take(10)
                .Select(sm => new RecentMovementDto(
                    sm.Id,
                    activeProducts.FirstOrDefault(p => p.Id == sm.ProductId)?.Name ?? "",
                    "Inbound",
                    sm.Quantity,
                    sm.CreatedAt,
                    sm.UserId.HasValue ? allUsers.FirstOrDefault(u => u.Id == sm.UserId.Value)?.FullName ?? "System" : "System"))
                .ToList();

            var outboundMovementData = allStockMovements
                .Where(movement => movement.Type == MovementType.Outbound)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .Select(movement => new RecentMovementDto(
                    movement.Id,
                    activeProducts.FirstOrDefault(p => p.Id == movement.ProductId)?.Name ?? "",
                    "Outbound",
                    movement.Quantity,
                    movement.CreatedAt,
                    movement.UserId.HasValue ? allUsers.FirstOrDefault(u => u.Id == movement.UserId.Value)?.FullName ?? "System" : "System"))
                .ToList();

            var recentMovements = inboundMovements
                .Concat(outboundMovementData)
                .OrderByDescending(movement => movement.CreatedAt)
                .Take(10)
                .ToList();

            var categoryTotals = allInventories
                .Select(inventory =>
                {
                    var product = activeProducts.FirstOrDefault(p => p.Id == inventory.ProductId);
                    var categoryName = product != null && categoryLookup.TryGetValue(product.CategoryId, out var cn) ? cn : "Uncategorized";
                    return new
                    {
                        inventory.Stock,
                        CategoryName = categoryName
                    };
                })
                .GroupBy(p => p.CategoryName)
                .Select(group => new
                {
                    CategoryName = group.Key,
                    TotalStock = group.Sum(product => product.Stock)
                })
                .OrderByDescending(group => group.TotalStock)
                .ToList();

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

            var currentPeriodSaleIds = allSales
                .Where(s => s.CreatedAt >= thirtyDaysAgo && s.CreatedAt < now)
                .Select(s => s.Id)
                .ToHashSet();

            var previousPeriodSaleIds = allSales
                .Where(s => s.CreatedAt >= sixtyDaysAgo && s.CreatedAt < thirtyDaysAgo)
                .Select(s => s.Id)
                .ToHashSet();

            var unitsSoldCurrentPeriod = allSaleItems
                .Where(si => currentPeriodSaleIds.Contains(si.SaleId))
                .Sum(si => (double)si.Quantity);

            var unitsSoldPreviousPeriod = allSaleItems
                .Where(si => previousPeriodSaleIds.Contains(si.SaleId))
                .Sum(si => (double)si.Quantity);

            var averageInventory = (double)allInventories.Sum(p => p.Stock);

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
