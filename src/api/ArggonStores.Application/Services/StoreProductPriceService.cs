using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class StoreProductPriceService
{
    private readonly PosDbContext _context;

    public StoreProductPriceService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<StoreProductPrice?> GetStoreProductPriceAsync(Guid storeId, Guid productId)
    {
        return await _context.StoreProductPrices
            .AsNoTracking()
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId);
    }

    public async Task<StoreProductPrice> UpdateStoreProductPriceAsync(
        Guid storeId,
        Guid productId,
        decimal price,
        Guid? changedByUserId = null)
    {
        if (price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        var storeExists = await _context.Stores.AnyAsync(s => s.Id == storeId);
        if (!storeExists)
            throw new InvalidOperationException("Store not found.");

        var productExists = await _context.Products.AnyAsync(p => p.Id == productId);
        if (!productExists)
            throw new InvalidOperationException("Product not found.");

        var isLinkedToStore = await _context.StoreProducts.AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId && sp.IsActive);
        if (!isLinkedToStore)
            throw new InvalidOperationException("Product is not linked to this store.");

        var now = DateTime.UtcNow;

        var storePrice = await _context.StoreProductPrices
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId);

        if (storePrice is null)
        {
            storePrice = new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = productId,
                Price = price,
                UpdatedAt = now
            };
            _context.StoreProductPrices.Add(storePrice);
        }
        else
        {
            storePrice.Price = price;
            storePrice.UpdatedAt = now;
        }

        _context.ProductPriceHistories.Add(new ProductPriceHistory
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            StoreId = storeId,
            Price = price,
            ChangedAt = now,
            ChangedByUserId = changedByUserId
        });

        await _context.SaveChangesAsync();

        return storePrice;
    }

    public async Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid storeId, Guid productId)
    {
        var history = await _context.ProductPriceHistories
            .AsNoTracking()
            .Where(h => h.StoreId == storeId && h.ProductId == productId)
            .OrderByDescending(h => h.ChangedAt)
            .Select(h => new PriceHistoryDto
            {
                Id = h.Id,
                ProductId = h.ProductId,
                StoreId = h.StoreId,
                Price = h.Price,
                ChangedAt = h.ChangedAt,
                ChangedByUserName = h.ChangedByUserId.HasValue
                    ? _context.Users.Where(u => u.Id == h.ChangedByUserId.Value).Select(u => u.FullName).FirstOrDefault()
                    : null
            })
            .ToListAsync();

        return history;
    }
}
