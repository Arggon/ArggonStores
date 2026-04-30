using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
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
            .Where(i => i.StoreId == storeId)
            .Join(
                _context.Products,
                i => i.ProductId,
                p => p.Id,
                (i, p) => new { Inventory = i, ProductName = p.Name })
            .AsNoTracking()
            .ToListAsync();

        return inventory.Select(x => new InventoryDto
        {
            ProductId = x.Inventory.ProductId,
            ProductName = x.ProductName,
            Stock = x.Inventory.Stock,
            MinStock = x.Inventory.MinStock,
            UpdatedAt = x.Inventory.UpdatedAt
        }).ToList();
    }

    public async Task<InventoryDto?> GetInventoryItemAsync(Guid storeId, Guid productId)
    {
        var storeExists = await _context.Stores.AnyAsync(s => s.Id == storeId);
        if (!storeExists)
            throw new InvalidOperationException("Store not found.");

        var inventory = await _context.StoreInventories
            .Where(i => i.StoreId == storeId && i.ProductId == productId)
            .Join(
                _context.Products,
                i => i.ProductId,
                p => p.Id,
                (i, p) => new { Inventory = i, ProductName = p.Name })
            .AsNoTracking()
            .FirstOrDefaultAsync();

        if (inventory is null)
            return null;

        return new InventoryDto
        {
            ProductId = inventory.Inventory.ProductId,
            ProductName = inventory.ProductName,
            Stock = inventory.Inventory.Stock,
            MinStock = inventory.Inventory.MinStock,
            UpdatedAt = inventory.Inventory.UpdatedAt
        };
    }

    public async Task<InventoryDto> UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto dto)
    {
        var now = DateTime.UtcNow;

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

        var isNewInventory = inventory is null;
        var previousStock = inventory?.Stock ?? 0m;

        if (inventory is null)
        {
            inventory = new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ProductId = productId,
                Stock = dto.Stock,
                MinStock = dto.MinStock,
                UpdatedAt = now
            };
            _context.StoreInventories.Add(inventory);
        }
        else
        {
            inventory.Stock = dto.Stock;
            inventory.MinStock = dto.MinStock;
            inventory.UpdatedAt = now;
        }

        if (isNewInventory || previousStock != dto.Stock)
        {
            decimal movementQuantity;
            MovementType movementType;
            string notes;

            if (isNewInventory)
            {
                movementQuantity = dto.Stock;
                movementType = MovementType.Inbound;
                notes = "Inventory created";
            }
            else
            {
                var delta = dto.Stock - previousStock;

                if (delta > 0)
                {
                    movementQuantity = delta;
                    movementType = MovementType.Inbound;
                    notes = "Inventory increased";
                }
                else
                {
                    movementQuantity = Math.Abs(delta);
                    movementType = MovementType.Outbound;
                    notes = "Inventory decreased";
                }
            }

            _context.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                StoreId = storeId,
                Quantity = movementQuantity,
                Type = movementType,
                CreatedAt = now,
                UserId = null,
                Notes = notes
            });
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
