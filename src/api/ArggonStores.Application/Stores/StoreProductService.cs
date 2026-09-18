using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ErrorOr;

namespace ArggonStores.Application.Stores;

public class StoreProductService : IStoreProductService
{
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStockVersionService _stockVersionService;

    public StoreProductService(
        IStoreProductRepository storeProductRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductPriceRepository storeProductPriceRepository,
        IStoreRepository storeRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        IStockVersionService stockVersionService)
    {
        _storeProductRepository = storeProductRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
        _storeRepository = storeRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _stockVersionService = stockVersionService;
    }

    // Typed result errors (task-migrate-storescontroller-to-typed-result-errors):
    // known failures are coded Error.Validation entries keeping today's 400 status
    // and business copy, so the controller maps them via ErrorHttpMapper instead of
    // echoing exception messages. "Store.NotFound" deliberately stays Validation
    // (400) — the previous contract for this endpoint — rather than Error.NotFound.
    public async Task<ErrorOr<List<ProductDto>>> GetProductsAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            return Error.Validation("Store.NotFound", "Store not found.");

        var productIds = await _storeProductRepository.GetActiveProductIdsAsync(storeId, cancellationToken);
        var products = await _productRepository.GetByIdsAsync(productIds, cancellationToken);

        var storePricesList = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId, productIds, cancellationToken);
        var resolvedPrices = storePricesList.ToDictionary(sp => sp.ProductId, sp => sp.Price);

        return products.Select(p => new ProductDto
        {
            Id = p.Id,
            Barcode = p.Barcode,
            Name = p.Name,
            Price = resolvedPrices.GetValueOrDefault(p.Id),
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

    public async Task<ErrorOr<List<ProductDto>>> SelectProductsAsync(Guid storeId, SelectProductsRequest request, CancellationToken cancellationToken = default)
    {
        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);
        if (store is null)
            return Error.Validation("Store.NotFound", "Store not found.");

        if (request.ProductIds is null || request.ProductIds.Count == 0)
            return Error.Validation("Store.ProductIds", "At least one product must be selected.");

        var validProducts = await _productRepository.GetByIdsAsync(request.ProductIds, cancellationToken);
        var validIds = validProducts.Select(p => p.Id).ToHashSet();

        var invalidIds = request.ProductIds.Where(id => !validIds.Contains(id)).ToList();
        if (invalidIds.Count > 0)
            return Error.Validation("Store.ProductIds", $"Products not found: {string.Join(", ", invalidIds)}");

        var existingLinks = await _storeProductRepository.GetByStoreAndProductIdsAsync(storeId, request.ProductIds, cancellationToken);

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
                await _storeProductRepository.AddAsync(storeProduct, cancellationToken);

                var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);
                var inventoryExists = inventory is not null;

                if (!inventoryExists)
                {
                    var storeInventory = new StoreInventory(
                        Guid.NewGuid(),
                        storeId,
                        productId,
                        0m,
                        0,
                        DateTime.UtcNow);
                    await _storeInventoryRepository.AddAsync(storeInventory, cancellationToken);
                }

                var price = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);
                var priceExists = price is not null;

                if (!priceExists)
                {
                    await _storeProductPriceRepository.AddAsync(new StoreProductPrice
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Price = 0m,
                        UpdatedAt = DateTime.UtcNow
                    }, cancellationToken);
                }
            }
            else if (!existing.IsActive)
            {
                existing.IsActive = true;
                existing.AddedAt = DateTime.UtcNow;
                _storeProductRepository.Update(existing);

                var price = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);
                var priceExists = price is not null;

                if (!priceExists)
                {
                    await _storeProductPriceRepository.AddAsync(new StoreProductPrice
                    {
                        Id = Guid.NewGuid(),
                        StoreId = storeId,
                        ProductId = productId,
                        Price = 0m,
                        UpdatedAt = DateTime.UtcNow
                    }, cancellationToken);
                }

                var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);
                var inventoryExists = inventory is not null;

                if (!inventoryExists)
                {
                    var storeInventory = new StoreInventory(
                        Guid.NewGuid(),
                        storeId,
                        productId,
                        0m,
                        0,
                        DateTime.UtcNow);
                    await _storeInventoryRepository.AddAsync(storeInventory, cancellationToken);
                }
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _stockVersionService.BumpAsync(storeId, cancellationToken);

        // The store was just verified above, so GetProductsAsync cannot fail here;
        // propagate defensively instead of assuming Success.
        var productsResult = await GetProductsAsync(storeId, cancellationToken);
        if (productsResult.IsError)
            return productsResult.Errors;

        return productsResult.Value;
    }

    public async Task<bool> RemoveProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        var link = await _storeProductRepository.GetByStoreAndProductAsync(storeId, productId, cancellationToken);

        if (link is null)
            return false;

        link.IsActive = false;
        _storeProductRepository.Update(link);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _stockVersionService.BumpAsync(storeId, cancellationToken);

        return true;
    }
}
