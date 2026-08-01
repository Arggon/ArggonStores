using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Stores;

public class StoreProductService : IStoreProductService
{
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;

    public StoreProductService(
        IStoreProductRepository storeProductRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductPriceRepository storeProductPriceRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork)
    {
        _storeProductRepository = storeProductRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<ProductDto>> GetProductsAsync(Guid storeId)
    {
        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            throw new InvalidOperationException("Store not found.");

        var storeProducts = await _storeProductRepository.GetAllAsync();
        var productIds = storeProducts
            .Where(sp => sp.StoreId == storeId && sp.IsActive)
            .Select(sp => sp.ProductId)
            .ToList();

        var allProducts = await _productRepository.GetAllAsync();
        var products = allProducts.Where(p => productIds.Contains(p.Id)).ToList();

        var storePricesList = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId, productIds);
        var storePriceDict = storePricesList.ToDictionary(sp => sp.ProductId, sp => sp.Price);
        var resolvedPrices = products.ToDictionary(p => p.Id, p => storePriceDict.GetValueOrDefault(p.Id, p.Price));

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
        var store = await _storeRepository.GetByIdAsync(storeId);
        if (store is null)
            throw new InvalidOperationException("Store not found.");

        if (request.ProductIds is null || request.ProductIds.Count == 0)
            throw new InvalidOperationException("At least one product must be selected.");

        var allProducts = await _productRepository.GetAllAsync();
        var validProducts = allProducts
            .Where(p => request.ProductIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToList();

        var invalidIds = request.ProductIds.Except(validProducts).ToList();
        if (invalidIds.Count > 0)
            throw new InvalidOperationException($"Products not found: {string.Join(", ", invalidIds)}");

        var allStoreProducts = await _storeProductRepository.GetAllAsync();
        var existingLinks = allStoreProducts
            .Where(sp => sp.StoreId == storeId && request.ProductIds.Contains(sp.ProductId))
            .ToList();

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
                await _storeProductRepository.AddAsync(storeProduct);

                var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId);
                var inventoryExists = inventory is not null;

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
                    await _storeInventoryRepository.AddAsync(storeInventory);
                }

                var price = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId);
                var priceExists = price is not null;

                if (!priceExists)
                {
                    var product = await _productRepository.GetByIdAsync(productId);

                    await _storeProductPriceRepository.AddAsync(new StoreProductPrice
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Price = product!.Price,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }
            else if (!existing.IsActive)
            {
                existing.IsActive = true;
                existing.AddedAt = DateTime.UtcNow;
                _storeProductRepository.Update(existing);

                var price = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId);
                var priceExists = price is not null;

                if (!priceExists)
                {
                    var product = await _productRepository.GetByIdAsync(productId);

                    await _storeProductPriceRepository.AddAsync(new StoreProductPrice
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Price = product!.Price,
                        UpdatedAt = DateTime.UtcNow
                    });
                }

                var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId);
                var inventoryExists = inventory is not null;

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
                    await _storeInventoryRepository.AddAsync(storeInventory);
                }
            }
        }

        await _unitOfWork.SaveChangesAsync();

        return await GetProductsAsync(storeId);
    }

    public async Task<bool> RemoveProductAsync(Guid storeId, Guid productId)
    {
        var link = await _storeProductRepository.GetByStoreAndProductAsync(storeId, productId);

        if (link is null)
            return false;

        link.IsActive = false;
        _storeProductRepository.Update(link);
        await _unitOfWork.SaveChangesAsync();

        return true;
    }
}
