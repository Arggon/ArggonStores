using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class StoreInventoryService
{
    private readonly PosDbContext _context;

    public StoreInventoryService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<List<InventoryDto>> GetInventoryAsync(Guid storeId)
    {
        var storeExists = await _context.Stores.AnyAsync(s => s.Id == storeId);
        if (!storeExists)
            throw new InvalidOperationException("Store not found.");

        var inventory = await _context.StoreInventories
            .Include(i => i.Product)
            .Where(i => i.StoreId == storeId)
            .AsNoTracking()
            .ToListAsync();

        return inventory.Select(i => new InventoryDto
        {
            ProductId = i.ProductId,
            ProductName = i.Product?.Name ?? string.Empty,
            Stock = i.Stock,
            MinStock = i.MinStock,
            UpdatedAt = i.UpdatedAt
        }).ToList();
    }

    public async Task<InventoryDto?> GetInventoryItemAsync(Guid storeId, Guid productId)
    {
        var storeExists = await _context.Stores.AnyAsync(s => s.Id == storeId);
        if (!storeExists)
            throw new InvalidOperationException("Store not found.");

        var inventory = await _context.StoreInventories
            .Include(i => i.Product)
            .FirstOrDefaultAsync(i => i.StoreId == storeId && i.ProductId == productId);

        if (inventory is null)
            return null;

        return new InventoryDto
        {
            ProductId = inventory.ProductId,
            ProductName = inventory.Product?.Name ?? string.Empty,
            Stock = inventory.Stock,
            MinStock = inventory.MinStock,
            UpdatedAt = inventory.UpdatedAt
        };
    }

    public async Task<InventoryDto> UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto dto)
    {
        var storeExists = await _context.Stores.AnyAsync(s => s.Id == storeId);
        if (!storeExists)
            throw new InvalidOperationException("Store not found.");

        var product = await _context.Products.FindAsync(productId);
        if (product is null)
            throw new InvalidOperationException("Product not found.");

        var storeProduct = await _context.StoreProducts
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId && sp.IsActive);

        if (storeProduct is null)
            throw new InvalidOperationException("Product is not linked to this store.");

        var inventory = await _context.StoreInventories
            .FirstOrDefaultAsync(i => i.StoreId == storeId && i.ProductId == productId);

        if (inventory is null)
        {
            inventory = new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = productId,
                Stock = dto.Stock,
                MinStock = dto.MinStock,
                UpdatedAt = DateTime.UtcNow
            };
            _context.StoreInventories.Add(inventory);
        }
        else
        {
            inventory.Stock = dto.Stock;
            inventory.MinStock = dto.MinStock;
            inventory.UpdatedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();

        return new InventoryDto
        {
            ProductId = productId,
            ProductName = product.Name,
            Stock = inventory.Stock,
            MinStock = inventory.MinStock,
            UpdatedAt = inventory.UpdatedAt
        };
    }
}