using ArggonStores.Application.Abstractions;
using ArggonStores.Shared;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Services;

public class ProductService : IProductService
{
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ProductService(
        IProductRepository productRepository,
        IStoreProductRepository storeProductRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductPriceRepository storeProductPriceRepository,
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork)
    {
        _productRepository = productRepository;
        _storeProductRepository = storeProductRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<PaginatedResponse<ProductDto>> GetProductsAsync(
        string? search,
        int page = 1,
        int pageSize = 20,
        Guid? categoryId = null,
        bool includeInactive = false,
        Guid? storeId = null)
    {
        var (products, totalCount) = await _productRepository.SearchPaginatedAsync(search, page, pageSize, categoryId, includeInactive, storeId);

        var productIds = products.Select(p => p.Id).ToList();
        Dictionary<Guid, decimal> resolvedPrices;
        if (storeId.HasValue && productIds.Count > 0)
        {
            var storePrices = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId.Value, productIds);
            resolvedPrices = storePrices.ToDictionary(sp => sp.ProductId, sp => sp.Price);
        }
        else
        {
            resolvedPrices = new Dictionary<Guid, decimal>();
        }

        Dictionary<Guid, (decimal Stock, int MinStock)> resolvedStock;
        if (storeId.HasValue && productIds.Count > 0)
        {
            var inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId.Value, productIds);
            resolvedStock = inventories.ToDictionary(sp => sp.ProductId, sp => (sp.Stock, sp.MinStock));
        }
        else
        {
            resolvedStock = new Dictionary<Guid, (decimal, int)>();
        }

        var items = products.Select(p => new ProductDto
        {
            Id = p.Id,
            Barcode = p.Barcode,
            Name = p.Name,
            Description = p.Description,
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
            },
            Stock = resolvedStock.GetValueOrDefault(p.Id).Stock,
            MinStock = resolvedStock.GetValueOrDefault(p.Id).MinStock
        }).ToList();
        
        return new PaginatedResponse<ProductDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ProductDto?> GetByBarcodeAsync(string barcode, Guid? storeId = null)
    {
        var product = await _productRepository.GetByBarcodeAsync(barcode, storeId);

        if (product is null)
            return null;

        decimal resolvedPrice = product.Price;
        decimal stock = 0;
        int minStock = 10;

        if (storeId.HasValue)
        {
            var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId.Value, product.Id);
            resolvedPrice = storePrice?.Price ?? product.Price;

            var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId.Value, product.Id);
            if (inventory != null)
            {
                stock = inventory.Stock;
                minStock = inventory.MinStock;
            }
        }

        return new ProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Price = resolvedPrice,
            BasePrice = product.Price,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
            IsActive = product.IsActive,
            Category = product.Category == null ? null : new CategoryDto
            {
                Name = product.Category.Name,
                ParentName = product.Category.ParentCategory?.Name
            },
            Stock = stock,
            MinStock = minStock
        };
    }

    public async Task<ProductDetailDto?> GetByIdAsync(Guid id, Guid? storeId = null)
    {
        var product = await _productRepository.GetByIdAsync(id);

        if (product is null)
            return null;

        decimal resolvedPrice;
        if (storeId.HasValue)
        {
            var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId.Value, product.Id);
            resolvedPrice = storePrice?.Price ?? product.Price;
        }
        else
        {
            resolvedPrice = product.Price;
        }

        return new ProductDetailDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = resolvedPrice,
            BasePrice = product.Price,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
            IsActive = product.IsActive,
            CreatedAt = product.CreatedAt,
            UpdatedAt = product.UpdatedAt,
            CategoryName = product.Category?.Name,
            Category = product.Category == null ? null : new CategoryDto
            {
                Name = product.Category.Name,
                ParentName = null
            }
        };
    }

    public async Task<ProductDetailDto> CreateAsync(CreateProductRequest request, Guid? storeId = null)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Product name is required.");

        if (request.Price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        var categoryExists = await _categoryRepository.ExistsAsync(request.CategoryId);
        if (!categoryExists)
            throw new InvalidOperationException("Category not found.");

        var now = DateTime.UtcNow;
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Barcode = request.Barcode,
            Name = request.Name,
            Description = request.Description,
            Price = request.Price,
            UnitType = Enum.Parse<UnitType>(request.UnitType, ignoreCase: true),
            TaxRate = request.TaxRate,
            CategoryId = request.CategoryId,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        await _productRepository.AddAsync(product);

        if (storeId.HasValue)
        {
            await _storeProductRepository.AddAsync(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                IsActive = true,
                AddedAt = now
            });

            await _storeInventoryRepository.AddAsync(new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                Stock = 0,
                MinStock = 0,
                UpdatedAt = now
            });

            await _storeProductPriceRepository.AddAsync(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                Price = request.Price,
                UpdatedAt = now
            });
        }

        await _unitOfWork.SaveChangesAsync();

        await _productRepository.InvalidateProductCacheAsync();

        return (await GetByIdAsync(product.Id, storeId))!;
    }

    public async Task<ProductDetailDto?> UpdateAsync(Guid id, UpdateProductRequest request, Guid? changedByUserId = null, Guid? storeId = null)
    {
        var product = await _productRepository.GetByIdAsync(id);
        if (product is null)
            return null;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Product name is required.");

        if (request.Price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        var oldPrice = product.Price;

        product.Barcode = request.Barcode;
        product.Name = request.Name;
        product.Description = request.Description;
        product.Price = request.Price;
        product.UnitType = Enum.Parse<UnitType>(request.UnitType, ignoreCase: true);
        product.TaxRate = request.TaxRate;
        product.CategoryId = request.CategoryId;
        product.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();

        if (oldPrice != request.Price)
        {
            await _storeProductPriceRepository.AddPriceHistoryAsync(new ProductPriceHistory
            {
                Id = Guid.NewGuid(),
                ProductId = id,
                Price = request.Price,
                ChangedAt = DateTime.UtcNow,
                ChangedByUserId = changedByUserId
            });
            await _unitOfWork.SaveChangesAsync();
        }

        await _productRepository.InvalidateProductCacheAsync();

        return await GetByIdAsync(id, storeId);
    }

    public async Task<bool> SoftDeleteAsync(Guid id)
    {
        var product = await _productRepository.GetByIdAsync(id);
        if (product is null)
            return false;

        product.IsActive = false;
        product.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();
        await _productRepository.InvalidateProductCacheAsync();
        return true;
    }

    public async Task<List<ProductCatalogDto>> GetCatalogAsync()
    {
        var products = await _productRepository.GetCatalogAsync();

        return products.Select(p => new ProductCatalogDto
        {
            Id = p.Id,
            Barcode = p.Barcode,
            Name = p.Name,
            Price = p.Price,
            UnitType = p.UnitType.ToString()
        }).ToList();
    }

    public async Task<List<ProductDto>> GetTopSellingAsync(Guid? storeId, int count = 9)
    {
        if (storeId == null) return new List<ProductDto>();

        var products = await _productRepository.GetTopSellingAsync(storeId.Value, count);

        var productIds = products.Select(p => p.Id).ToList();
        Dictionary<Guid, decimal> resolvedPrices;
        Dictionary<Guid, (decimal Stock, int MinStock)> resolvedStock;
        if (storeId.HasValue && productIds.Count > 0)
        {
            var storePrices = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId.Value, productIds);
            resolvedPrices = storePrices.ToDictionary(sp => sp.ProductId, sp => sp.Price);

            var inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId.Value, productIds);
            resolvedStock = inventories.ToDictionary(sp => sp.ProductId, sp => (sp.Stock, sp.MinStock));
        }
        else
        {
            resolvedPrices = new Dictionary<Guid, decimal>();
            resolvedStock = new Dictionary<Guid, (decimal, int)>();
        }

        return products.Select(p => new ProductDto
        {
            Id = p.Id,
            Name = p.Name,
            Barcode = p.Barcode,
            Price = resolvedPrices.GetValueOrDefault(p.Id, p.Price),
            BasePrice = p.Price,
            UnitType = p.UnitType.ToString(),
            TaxRate = p.TaxRate,
            CategoryId = p.CategoryId,
            IsActive = p.IsActive,
            Stock = resolvedStock.GetValueOrDefault(p.Id).Stock,
            MinStock = resolvedStock.GetValueOrDefault(p.Id).MinStock
        }).ToList();
    }

    public async Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, Guid storeId)
    {
        var history = await _storeProductPriceRepository.GetPriceHistoryAsync(storeId, productId);

        return history.Select(h => new PriceHistoryDto
        {
            Id = h.Id,
            ProductId = h.ProductId,
            StoreId = h.StoreId,
            Price = h.Price,
            ChangedAt = h.ChangedAt,
            ChangedByUserName = null
        }).ToList();
    }
}
