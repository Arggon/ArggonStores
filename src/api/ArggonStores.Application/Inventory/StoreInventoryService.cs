using ArggonStores.Application.Inventory;
using ArggonStores.Shared.Inventory;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ErrorOr;

namespace ArggonStores.Application.Inventory;

public class StoreInventoryService : IStoreInventoryService
{
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStockVersionService _stockVersionService;

    public StoreInventoryService(
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductRepository storeProductRepository,
        IStockMovementRepository stockMovementRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        IStockVersionService stockVersionService)
    {
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductRepository = storeProductRepository;
        _stockMovementRepository = stockMovementRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _stockVersionService = stockVersionService;
    }

    public async Task<List<InventoryDto>> GetInventoryAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            throw new DomainValidationException("Store not found.");

        var inventories = await _storeInventoryRepository.GetByStoreAsync(storeId, cancellationToken);

        var productIds = inventories.Select(i => i.ProductId).Distinct().ToList();
        var products = await _productRepository.GetByIdsAsync(productIds, cancellationToken);
        var productNames = products.ToDictionary(p => p.Id, p => p.Name);

        return inventories.Select(i => new InventoryDto
        {
            ProductId = i.ProductId,
            // CS8601: GetValueOrDefault yields null when the row's product is missing;
            // the DTO contract is non-nullable, so fall back to empty (same idiom as
            // GetInventoryItemAsync below).
            ProductName = productNames.GetValueOrDefault(i.ProductId) ?? string.Empty,
            Stock = i.Stock,
            MinStock = i.MinStock,
            UpdatedAt = i.UpdatedAt
        }).ToList();
    }

    public async Task<InventoryDto?> GetInventoryItemAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            throw new DomainValidationException("Store not found.");

        var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);

        if (inventory is null)
            return null;

        var product = await _productRepository.GetByIdAsync(productId, cancellationToken);

        return new InventoryDto
        {
            ProductId = inventory.ProductId,
            ProductName = product?.Name ?? "",
            Stock = inventory.Stock,
            MinStock = inventory.MinStock,
            UpdatedAt = inventory.UpdatedAt
        };
    }

    // Typed result errors (task-migrate-storescontroller-to-typed-result-errors):
    // known failures are coded Error.Validation entries keeping today's 400 status
    // and business copy, mapped by ErrorHttpMapper instead of catch-and-echo.
    // "Store.NotFound"/"Product.NotFound" deliberately stay Validation (400) — the
    // previous contract for this endpoint — rather than Error.NotFound (404).
    public async Task<ErrorOr<InventoryDto>> UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto dto, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            return Error.Validation("Store.NotFound", "Store not found.");

        var product = await _productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null)
            return Error.Validation("Product.NotFound", "Product not found.");

        var storeProduct = await _storeProductRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);

        if (storeProduct is null || !storeProduct.IsActive)
            return Error.Validation("Store.ProductNotLinked", "Product is not linked to this store.");

        var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);

        var isNewInventory = inventory is null;
        var previousStock = inventory?.Stock ?? 0m;

        if (inventory is null)
        {
            inventory = new StoreInventory(
                Guid.NewGuid(),
                storeId,
                productId,
                dto.Stock,
                dto.MinStock,
                DateTime.UtcNow);
            await _storeInventoryRepository.AddAsync(inventory, cancellationToken);
        }
        else
        {
            inventory.SetStock(dto.Stock, dto.MinStock);
            _storeInventoryRepository.Update(inventory);
        }

        var stockMutated = isNewInventory || previousStock != dto.Stock;

        if (stockMutated)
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
            }, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (stockMutated)
        {
            await _stockVersionService.BumpAsync(storeId, cancellationToken);
        }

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
