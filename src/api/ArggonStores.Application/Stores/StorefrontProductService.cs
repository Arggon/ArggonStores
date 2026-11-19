using ArggonStores.Application.Common;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Stores;

public class StorefrontProductService : IStorefrontProductService
{
    private readonly IStorefrontProductRepository _storefrontProductRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IProductImageRepository _productImageRepository;

    public StorefrontProductService(
        IStorefrontProductRepository storefrontProductRepository,
        IStoreProductPriceResolver priceResolver,
        IStoreInventoryRepository storeInventoryRepository,
        IProductImageRepository productImageRepository)
    {
        _storefrontProductRepository = storefrontProductRepository;
        _priceResolver = priceResolver;
        _storeInventoryRepository = storeInventoryRepository;
        _productImageRepository = productImageRepository;
    }

    public async Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(
        string? search,
        int page,
        int pageSize,
        Guid? categoryId,
        Guid? storeId = null,
        CancellationToken cancellationToken = default)
    {
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, pageSize);

        var (products, totalCount) = await _storefrontProductRepository.GetActiveWithStockAsync(
            storeId, normalizedPage, normalizedPageSize, search, categoryId, cancellationToken);

        var productIds = products.Select(p => p.Id).ToList();

        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId, cancellationToken);
        // #1034: require store scope at the repository. HTTP storefront always passes storeId.
        var inventories = storeId.HasValue
            ? await _storeInventoryRepository.GetStockForProductIdsAsync(storeId.Value, productIds, cancellationToken)
            : [];

        var availableStockByProduct = inventories
            .GroupBy(si => si.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(si => si.Stock));

        var imagesByProduct = await GetImagesByProductAsync(productIds, cancellationToken);

        // The "priceable" (positive configured price) filter is owned by the
        // repository query, applied before Skip/Take and before the count, so
        // pages are full and TotalCount matches the displayed items. No
        // post-paging filtering here (bug-pagination-underfills-pages-with-price-filter).
        return new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.Select(p =>
            {
                availableStockByProduct.TryGetValue(p.Id, out var stock);
                return new StorefrontProductDto
                {
                    Id = p.Id,
                    Barcode = p.Barcode,
                    Name = p.Name,
                    Description = p.Description,
                    Price = resolvedPrices.GetValueOrDefault(p.Id),
                    TaxRate = p.TaxRate,
                    UnitType = p.UnitType.ToString(),
                    CategoryId = p.CategoryId,
                    CategoryName = p.Category?.Name,
                    AvailableStock = stock,
                    InStock = stock > 0,
                    Perishable = p.Perishable,
                    Images = ProductImageMapper.ForProduct(imagesByProduct, p.Id)
                };
            }).ToList(),
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount
        };
    }

    public async Task<StorefrontProductDto?> GetProductByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var product = await _storefrontProductRepository.GetByIdWithStockAsync(id, storeId, cancellationToken);

        if (product is null || !product.IsActive)
            return null;

        // #1034: scoped stock load; no cross-store sum when storeId is absent.
        var inventories = storeId.HasValue
            ? await _storeInventoryRepository.GetStockForProductIdsAsync(storeId.Value, [id], cancellationToken)
            : [];
        var availableStock = inventories
            .Where(si => si.ProductId == id)
            .Select(si => (decimal?)si.Stock)
            .FirstOrDefault() ?? 0m;

        var resolvedPrice = await _priceResolver.GetPriceAsync(product.Id, storeId, cancellationToken);

        if (resolvedPrice <= 0)
            return null;

        return new StorefrontProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = resolvedPrice,
            TaxRate = product.TaxRate,
            UnitType = product.UnitType.ToString(),
            CategoryId = product.CategoryId,
            CategoryName = product.Category?.Name,
            AvailableStock = availableStock,
            InStock = availableStock > 0,
            Images = ProductImageMapper.ToDtos(
                await _productImageRepository.GetReferencesByProductIdsAsync([product.Id], cancellationToken))
        };
    }

    /// <summary>
    /// Batch-loads the image references of the given products (no bytes) and groups them by
    /// product id, so the storefront listing resolves each product's primary image with one query.
    /// </summary>
    private async Task<Dictionary<Guid, IReadOnlyList<ProductImageDto>>> GetImagesByProductAsync(
        List<Guid> productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
            return [];

        var images = await _productImageRepository.GetReferencesByProductIdsAsync(productIds, cancellationToken);
        return ProductImageMapper.GroupByProduct(images);
    }

    public async Task<List<StorefrontCategoryDto>> GetCategoriesAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var categories = await _storefrontProductRepository.GetCategoriesWithActiveProductsAsync(storeId, cancellationToken);

        return categories
            .Select(c => new StorefrontCategoryDto
            {
                Id = c.Id,
                Name = c.Name
            })
            .ToList();
    }
}
