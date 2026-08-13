using ArggonStores.Application.Stores;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Stores;

public class StorefrontProductService : IStorefrontProductService
{
    private readonly IStorefrontProductRepository _storefrontProductRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IStoreInventoryRepository _storeInventoryRepository;

    public StorefrontProductService(
        IStorefrontProductRepository storefrontProductRepository,
        IStoreProductPriceResolver priceResolver,
        IStoreInventoryRepository storeInventoryRepository)
    {
        _storefrontProductRepository = storefrontProductRepository;
        _priceResolver = priceResolver;
        _storeInventoryRepository = storeInventoryRepository;
    }

    public async Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(
        string? search,
        int page,
        int pageSize,
        Guid? categoryId,
        Guid? storeId = null)
    {
        var allProducts = storeId.HasValue
            ? await _storefrontProductRepository.GetActiveByStoreAsync(storeId.Value)
            : await _storefrontProductRepository.GetAllAsync();
        var allInventories = await _storeInventoryRepository.GetAllAsync();

        var productsWithStock = allProducts
            .Where(p => p.IsActive && allInventories.Any(si =>
                si.ProductId == p.Id && si.Stock > 0 && (!storeId.HasValue || si.StoreId == storeId.Value)));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            productsWithStock = productsWithStock.Where(p =>
                p.Name.ToLower().Contains(lower) || p.Barcode.ToLower().Contains(lower));
        }

        if (categoryId.HasValue)
        {
            productsWithStock = productsWithStock.Where(p => p.CategoryId == categoryId.Value);
        }

        var orderedProducts = productsWithStock.OrderBy(p => p.Name).ToList();

        var allProductIds = orderedProducts.Select(p => p.Id).ToList();
        var resolvedPrices = await _priceResolver.GetPricesAsync(allProductIds, storeId);

        orderedProducts = orderedProducts
            .Where(p => resolvedPrices.GetValueOrDefault(p.Id) > 0)
            .ToList();

        var totalCount = orderedProducts.Count;
        var pagedProducts = orderedProducts
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var productIds = pagedProducts.Select(p => p.Id).ToList();

        var availableStocks = allInventories
            .Where(si => productIds.Contains(si.ProductId) && (!storeId.HasValue || si.StoreId == storeId.Value))
            .GroupBy(si => si.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(si => si.Stock));

        return new PaginatedResponse<StorefrontProductDto>
        {
            Items = pagedProducts.Select(p =>
            {
                availableStocks.TryGetValue(p.Id, out var stock);
                return new StorefrontProductDto
                {
                    Id = p.Id,
                    Barcode = p.Barcode,
                    Name = p.Name,
                    Description = p.Description,
                    Price = resolvedPrices.GetValueOrDefault(p.Id),
                    TaxRate = p.TaxRate,
                    UnitType = p.UnitType.ToString(),
                    CategoryName = p.Category?.Name,
                    AvailableStock = stock,
                    InStock = stock > 0
                };
            }).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<StorefrontProductDto?> GetProductByIdAsync(Guid id, Guid? storeId = null)
    {
        var product = await _storefrontProductRepository.GetByIdWithStockAsync(id, storeId);

        if (product is null || !product.IsActive)
            return null;

        var allInventories = await _storeInventoryRepository.GetAllAsync();
        var productInventories = allInventories.Where(si => si.ProductId == id);

        var availableStock = storeId.HasValue
            ? productInventories
                .Where(si => si.StoreId == storeId.Value)
                .Select(si => (decimal?)si.Stock)
                .FirstOrDefault() ?? 0m
            : (decimal)productInventories.Sum(si => si.Stock);

        var resolvedPrice = await _priceResolver.GetPriceAsync(product.Id, storeId);

        if (resolvedPrice <= 0)
            return null;

        return new StorefrontProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = resolvedPrice,
            TaxRate = product.TaxRate,
            UnitType = product.UnitType.ToString(),
            CategoryName = product.Category?.Name,
            AvailableStock = availableStock,
            InStock = availableStock > 0
        };
    }
}
