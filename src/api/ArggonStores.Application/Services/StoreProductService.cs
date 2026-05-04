using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class StoreProductService
{
    private readonly PosDbContext _context;
    private readonly IStoreProductPriceResolver _priceResolver;

    public StoreProductService(PosDbContext context, IStoreProductPriceResolver priceResolver)
    {
        _context = context;
        _priceResolver = priceResolver;
    }

    public async Task<List<ProductDto>> GetProductsAsync(Guid storeId)
    {
        var storeExists = await _context.Stores.AnyAsync(s => s.Id == storeId);
        if (!storeExists)
            throw new InvalidOperationException("Store not found.");

        var productIds = await _context.StoreProducts
            .Where(sp => sp.StoreId == storeId && sp.IsActive)
            .Select(sp => sp.ProductId)
            .ToListAsync();

        var products = await _context.Products
            .Include(p => p.Category)
                .ThenInclude(c => c!.ParentCategory)
            .Where(p => productIds.Contains(p.Id))
            .AsNoTracking()
            .ToListAsync();

        var resolvedPrices = await _priceResolver.GetPricesAsync(products.Select(p => p.Id), storeId);

        return products.Select(p => new ProductDto
        {
            Id = p.Id,
            Barcode = p.Barcode,
            Name = p.Name,
            Price = resolvedPrices.GetValueOrDefault(p.Id, p.Price),
            BasePrice = p.Price,
            UnitType = p.UnitType.ToString(),
            TaxRate = p.TaxRate,
            CategoryId = p.CategoryId,
            IsActive = p.IsActive,
            Category = p.Category == null ? null : new CategoryDto
            {
                Name = p.Category.Name,
                ParentName = p.Category.ParentCategory != null ? p.Category.ParentCategory.Name : null
            }
        }).ToList();
    }

    public async Task<List<ProductDto>> SelectProductsAsync(Guid storeId, SelectProductsRequest request)
    {
        var store = await _context.Stores.FindAsync(storeId);
        if (store is null)
            throw new InvalidOperationException("Store not found.");

        if (request.ProductIds is null || request.ProductIds.Count == 0)
            throw new InvalidOperationException("At least one product must be selected.");

        var validProducts = await _context.Products
            .Where(p => request.ProductIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync();

        var invalidIds = request.ProductIds.Except(validProducts).ToList();
        if (invalidIds.Count > 0)
            throw new InvalidOperationException($"Products not found: {string.Join(", ", invalidIds)}");

        var existingLinks = await _context.StoreProducts
            .Where(sp => sp.StoreId == storeId && request.ProductIds.Contains(sp.ProductId))
            .ToListAsync();

        foreach (var productId in request.ProductIds)
        {
            var existing = existingLinks.FirstOrDefault(sp => sp.ProductId == productId);
            if (existing is null)
            {
                var storeProduct = new StoreProduct
                {
                    Id = Guid.NewGuid(),
                    StoreId = storeId,
                    ProductId = productId,
                    AddedAt = DateTime.UtcNow,
                    IsActive = true
                };
                _context.StoreProducts.Add(storeProduct);

                var inventoryExists = await _context.StoreInventories
                    .AnyAsync(si => si.StoreId == storeId && si.ProductId == productId);

                if (!inventoryExists)
                {
                    var storeInventory = new StoreInventory
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Stock = 0,
                        MinStock = 0,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.StoreInventories.Add(storeInventory);
                }

                var priceExists = await _context.StoreProductPrices
                    .AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId);

                if (!priceExists)
                {
                    var product = await _context.Products
                        .AsNoTracking()
                        .FirstAsync(p => p.Id == productId);

                    _context.StoreProductPrices.Add(new StoreProductPrice
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Price = product.Price,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }
            else if (!existing.IsActive)
            {
                existing.IsActive = true;
                existing.AddedAt = DateTime.UtcNow;

                var priceExists = await _context.StoreProductPrices
                    .AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId);

                if (!priceExists)
                {
                    var product = await _context.Products
                        .AsNoTracking()
                        .FirstAsync(p => p.Id == productId);

                    _context.StoreProductPrices.Add(new StoreProductPrice
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Price = product.Price,
                        UpdatedAt = DateTime.UtcNow
                    });
                }

                var inventoryExists = await _context.StoreInventories
                    .AnyAsync(si => si.StoreId == storeId && si.ProductId == productId);

                if (!inventoryExists)
                {
                    var storeInventory = new StoreInventory
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Stock = 0,
                        MinStock = 0,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.StoreInventories.Add(storeInventory);
                }
            }
        }

        await _context.SaveChangesAsync();

        return await GetProductsAsync(storeId);
    }

    public async Task<bool> RemoveProductAsync(Guid storeId, Guid productId)
    {
        var link = await _context.StoreProducts
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId);

        if (link is null)
            return false;

        link.IsActive = false;
        await _context.SaveChangesAsync();

        return true;
    }
}
