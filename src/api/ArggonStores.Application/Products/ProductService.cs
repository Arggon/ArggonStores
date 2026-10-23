using ArggonStores.Application.Common;
using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Application.Products;

public class ProductService : IProductService
{
    private readonly IProductRepository _productRepository;
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IStockVersionService _stockVersionService;

    public ProductService(
        IProductRepository productRepository,
        IStoreProductRepository storeProductRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductPriceRepository storeProductPriceRepository,
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        IStoreProductPriceResolver priceResolver,
        IStockVersionService stockVersionService)
    {
        _productRepository = productRepository;
        _storeProductRepository = storeProductRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _priceResolver = priceResolver;
        _stockVersionService = stockVersionService;
    }

    public async Task<PaginatedResponse<ProductDto>> GetProductsAsync(
        string? search,
        int page = 1,
        int pageSize = 20,
        Guid? categoryId = null,
        bool includeInactive = false,
        Guid? storeId = null,
        CancellationToken cancellationToken = default)
    {
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, pageSize);
        var (products, totalCount) = await _productRepository.SearchPaginatedAsync(search, normalizedPage, normalizedPageSize, categoryId, includeInactive, storeId, cancellationToken);

        var productIds = products.Select(p => p.Id).ToList();
        Dictionary<Guid, decimal> resolvedPrices;
        if (storeId.HasValue && productIds.Count > 0)
        {
            var storePrices = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId.Value, productIds, cancellationToken);
            resolvedPrices = storePrices.ToDictionary(sp => sp.ProductId, sp => sp.Price);
        }
        else
        {
            resolvedPrices = new Dictionary<Guid, decimal>();
        }

        Dictionary<Guid, (decimal Stock, int MinStock)> resolvedStock;
        if (storeId.HasValue && productIds.Count > 0)
        {
            var inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId.Value, productIds, cancellationToken);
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
            Price = resolvedPrices.GetValueOrDefault(p.Id),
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
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ProductDto?> GetByBarcodeAsync(string barcode, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var product = await _productRepository.GetByBarcodeAsync(barcode, cancellationToken);

        if (product is null)
            return null;

        decimal resolvedPrice = 0m;
        decimal stock = 0;
        int minStock = 10;

        if (storeId.HasValue)
        {
            var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId.Value, product.Id, cancellationToken);
            resolvedPrice = storePrice?.Price ?? 0m;

            var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(storeId.Value, product.Id, cancellationToken);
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

    public async Task<ProductDetailDto?> GetByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var product = await _productRepository.GetByIdAsync(id, cancellationToken);

        if (product is null)
            return null;

        if (storeId.HasValue && !await _storeProductRepository.ExistsAsync(storeId.Value, id, cancellationToken))
            return null;

        decimal resolvedPrice = 0m;
        if (storeId.HasValue)
        {
            var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId.Value, product.Id, cancellationToken);
            resolvedPrice = storePrice?.Price ?? 0m;
        }

        return new ProductDetailDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = resolvedPrice,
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

    public async Task<ProductDetailDto> CreateAsync(CreateProductRequest request, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainValidationException("Product name is required.");

        if (request.Price <= 0)
            throw new DomainValidationException("Price must be greater than zero.");

        ValidateTaxRate(request.TaxRate);

        // Issue #729: a product created without a store would be Platform-owned and
        // uneditable by anyone, so a store is required.
        if (storeId is null)
            throw new DomainValidationException("A store is required to create a product.");

        var categoryExists = await _categoryRepository.ExistsAsync(request.CategoryId, cancellationToken);
        if (!categoryExists)
            throw new DomainValidationException("Category not found.");

        var now = DateTime.UtcNow;
        var product = new Product(
            Guid.NewGuid(),
            request.Barcode,
            request.Name,
            request.Description,
            Enum.Parse<UnitType>(request.UnitType, ignoreCase: true),
            request.TaxRate,
            request.CategoryId,
            now);

        product.AssignOwner(storeId.Value);

        await _productRepository.AddAsync(product, cancellationToken);

        if (storeId.HasValue)
        {
            await _storeProductRepository.AddAsync(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                IsActive = true,
                AddedAt = now
            }, cancellationToken);

            await _storeInventoryRepository.AddAsync(new StoreInventory(
                Guid.NewGuid(),
                storeId.Value,
                product.Id,
                0m,
                0,
                now), cancellationToken);

            await _storeProductPriceRepository.AddAsync(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                Price = request.Price,
                UpdatedAt = now
            }, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _productRepository.InvalidateProductCacheAsync(cancellationToken);

        if (storeId.HasValue)
            await _stockVersionService.BumpAsync(storeId.Value, cancellationToken);

        return (await GetByIdAsync(product.Id, storeId, cancellationToken))!;
    }

    public async Task<ProductDetailDto?> UpdateAsync(Guid id, UpdateProductRequest request, Guid? changedByUserId = null, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var product = await _productRepository.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return null;

        // Issue #729: only the owning store may edit the catalog row, and only while
        // it is still linked to it. An existing row the caller may not manage is a 403.
        // An existing product with no caller store is a 403 too; only a missing id is a 404.
        if (storeId is null)
            throw new CatalogOwnershipException(nameof(Product), id);
        await EnsureCanManageAsync(product, storeId.Value, cancellationToken);

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainValidationException("Product name is required.");

        if (request.Price <= 0)
            throw new DomainValidationException("Price must be greater than zero.");

        ValidateTaxRate(request.TaxRate);

        product.Update(
            request.Barcode,
            request.Name,
            request.Description,
            Enum.Parse<UnitType>(request.UnitType, ignoreCase: true),
            request.TaxRate,
            request.CategoryId);

        var now = DateTime.UtcNow;
        decimal oldStorePrice = 0m;

        if (storeId.HasValue)
        {
            var storePrice = await _storeProductPriceRepository.GetByStoreAndProductAsync(storeId.Value, id, cancellationToken);
            if (storePrice is not null)
            {
                oldStorePrice = storePrice.Price;
                storePrice.Price = request.Price;
                storePrice.UpdatedAt = now;
            }
            else
            {
                await _storeProductPriceRepository.AddAsync(new StoreProductPrice
                {
                    Id = Guid.NewGuid(),
                    StoreId = storeId.Value,
                    ProductId = id,
                    Price = request.Price,
                    UpdatedAt = now
                }, cancellationToken);
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (oldStorePrice != request.Price)
        {
            await _storeProductPriceRepository.AddPriceHistoryAsync(new ProductPriceHistory
            {
                Id = Guid.NewGuid(),
                ProductId = id,
                StoreId = storeId,
                Price = request.Price,
                ChangedAt = now,
                ChangedByUserId = changedByUserId
            }, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await _productRepository.InvalidateProductCacheAsync(cancellationToken);

        if (storeId.HasValue)
        {
            await _priceResolver.InvalidatePriceCacheAsync(id, storeId, cancellationToken);
            await _stockVersionService.BumpAsync(storeId.Value, cancellationToken);
        }

        return await GetByIdAsync(id, storeId, cancellationToken);
    }

    /// <summary>
    /// Deny by default (issue #729): the caller's store must own the product
    /// (<see cref="OwnerType.Store"/>) and still be actively linked to it (inactive links do not count, matching the backfill). Platform-owned rows,
    /// other stores' rows and unknown owner types throw <see cref="CatalogOwnershipException"/> (403).
    /// TODO(#729): allow a future platform-admin role to manage Platform-owned products.
    /// </summary>
    private async Task EnsureCanManageAsync(Product product, Guid storeId, CancellationToken cancellationToken)
    {
        if (!product.IsOwnedBy(storeId)
            || !await _storeProductRepository.ExistsActiveAsync(storeId, product.Id, cancellationToken))
        {
            throw new CatalogOwnershipException(nameof(Product), product.Id);
        }
    }

    public async Task<bool> SoftDeleteAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var product = await _productRepository.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return false;

        if (storeId is null)
            throw new CatalogOwnershipException(nameof(Product), id);
        await EnsureCanManageAsync(product, storeId.Value, cancellationToken);

        product.Deactivate();

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _productRepository.InvalidateProductCacheAsync(cancellationToken);

        if (storeId.HasValue)
            await _stockVersionService.BumpAsync(storeId.Value, cancellationToken);

        return true;
    }

    public async Task<PaginatedResponse<ProductCatalogDto>> GetCatalogAsync(int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, pageSize);
        var (products, totalCount) = await _productRepository.GetCatalogPaginatedAsync(normalizedPage, normalizedPageSize, cancellationToken);

        return new PaginatedResponse<ProductCatalogDto>
        {
            Items = products.Select(p => new ProductCatalogDto
            {
                Id = p.Id,
                Barcode = p.Barcode,
                Name = p.Name,
                UnitType = p.UnitType.ToString(),
                Category = p.Category == null ? null : new CategoryDto
                {
                    Name = p.Category.Name,
                    ParentName = p.Category.ParentCategory?.Name
                }
            }).ToList(),
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount
        };
    }

    public async Task<List<ProductDto>> GetTopSellingAsync(Guid? storeId, int count = 9, CancellationToken cancellationToken = default)
    {
        if (storeId == null) return new List<ProductDto>();

        var products = await _productRepository.GetTopSellingAsync(storeId.Value, count, cancellationToken);

        var productIds = products.Select(p => p.Id).ToList();
        Dictionary<Guid, decimal> resolvedPrices;
        Dictionary<Guid, (decimal Stock, int MinStock)> resolvedStock;
        if (storeId.HasValue && productIds.Count > 0)
        {
            var storePrices = await _storeProductPriceRepository.GetPricesForProductsAsync(storeId.Value, productIds, cancellationToken);
            resolvedPrices = storePrices.ToDictionary(sp => sp.ProductId, sp => sp.Price);

            var inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId.Value, productIds, cancellationToken);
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
            Price = resolvedPrices.GetValueOrDefault(p.Id),
            UnitType = p.UnitType.ToString(),
            TaxRate = p.TaxRate,
            CategoryId = p.CategoryId,
            IsActive = p.IsActive,
            Stock = resolvedStock.GetValueOrDefault(p.Id).Stock,
            MinStock = resolvedStock.GetValueOrDefault(p.Id).MinStock
        }).ToList();
    }

    public async Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, Guid storeId, CancellationToken cancellationToken = default)
    {
        var history = await _storeProductPriceRepository.GetPriceHistoryAsync(storeId, productId, cancellationToken);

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

    /// <summary>
    /// Rejects tax rates outside the canonical fraction range (0.21 = 21%) so no
    /// client can persist an out-of-range rate (bug-product-form-tax-rate-percent-trap;
    /// the bound lives once in <see cref="TaxRateSemantics"/>), and rates finer than
    /// the supported stored scale (<see cref="TaxRateSemantics.MaxFractionDecimalDigits"/>)
    /// so no client can persist a value the decimal(18,4) column would silently round
    /// (bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs; the POS form
    /// enforces the equivalent percent-side bound at its boundary).
    /// </summary>
    private static void ValidateTaxRate(decimal taxRate)
    {
        if (!TaxRateSemantics.IsValidFraction(taxRate))
        {
            throw new DomainValidationException(
                $"Tax rate must be a fraction between {TaxRateSemantics.MinFraction} and {TaxRateSemantics.MaxFraction} (0.21 = 21%).");
        }

        if (!TaxRateSemantics.IsAtSupportedFractionPrecision(taxRate))
        {
            throw new DomainValidationException(
                $"Tax rate supports at most {TaxRateSemantics.MaxFractionDecimalDigits} decimal places (0.005 = 0.5%).");
        }
    }
}
