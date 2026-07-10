using ArggonStores.Application.Abstractions;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Services;

public class StoreInventoryService : IStoreInventoryService
{
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;

    public StoreInventoryService(
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductRepository storeProductRepository,
        IStockMovementRepository stockMovementRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork)
    {
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductRepository = storeProductRepository;
        _stockMovementRepository = stockMovementRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<InventoryDto>> GetInventoryAsync(Guid storeId)
    {
        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            throw new InvalidOperationException("Store not found.");

        var allInventories = await _storeInventoryRepository.GetAllAsync();
        var inventories = allInventories.Where(i => i.StoreId == storeId).ToList();

        var allProducts = await _productRepository.GetAllAsync();

        var inventoryData = inventories.Join(
            allProducts,
            i => i.ProductId,
            p => p.Id,
            (i, p) => new { Inventory = i, ProductName = p.Name }).ToList();

        return inventoryData.Select(x => new InventoryDto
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
        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            throw new InvalidOperationException("Store not found.");

        var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId);

        if (inventory is null)
            return null;

        var product = await _productRepository.GetByIdAsync(productId);

        return new InventoryDto
        {
            ProductId = inventory.ProductId,
            ProductName = product?.Name ?? "",
            Stock = inventory.Stock,
            MinStock = inventory.MinStock,
            UpdatedAt = inventory.UpdatedAt
        };
    }

    public async Task<InventoryDto> UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto dto)
    {
        var now = DateTime.UtcNow;

        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            throw new InvalidOperationException("Store not found.");

        var product = await _productRepository.GetByIdAsync(productId);
        if (product is null)
            throw new InvalidOperationException("Product not found.");

        var storeProduct = await _storeProductRepository.GetByStoreAndProductAsync(storeId, productId);

        if (storeProduct is null || !storeProduct.IsActive)
            throw new InvalidOperationException("Product is not linked to this store.");

        var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId);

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
            await _storeInventoryRepository.AddAsync(inventory);
        }
        else
        {
            inventory.Stock = dto.Stock;
            inventory.MinStock = dto.MinStock;
            inventory.UpdatedAt = now;
            _storeInventoryRepository.Update(inventory);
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

            await _stockMovementRepository.AddAsync(new StockMovement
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

        await _unitOfWork.SaveChangesAsync();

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
