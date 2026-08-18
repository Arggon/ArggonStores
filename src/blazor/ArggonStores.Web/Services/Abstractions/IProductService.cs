
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for product catalog management with query caching.
/// Covers CRUD operations, barcode lookup, and catalog listings.
/// </summary>
public interface IProductService
{
    /// <summary>Gets a paginated list of products, optionally filtered by search term and category.</summary>
    Task<QueryResult<PaginatedResponse<ProductDto>>> GetProductsAsync(
        int page = 1, int pageSize = 20, string? search = null, string? categoryId = null,
        CancellationToken ct = default);
    /// <summary>Looks up a product by its barcode.</summary>
    Task<QueryResult<ProductDto>> GetProductByBarcodeAsync(string barcode, CancellationToken ct = default);
    /// <summary>Gets a single product by its ID.</summary>
    Task<QueryResult<ProductDto>> GetProductAsync(Guid id, CancellationToken ct = default);
    /// <summary>Gets the top-selling products for the current store.</summary>
    Task<QueryResult<List<ProductDto>>> GetTopSellingAsync(CancellationToken ct = default);
    /// <summary>Gets the full product catalog for the current store.</summary>
    Task<QueryResult<PaginatedResponse<ProductCatalogDto>>> GetCatalogAsync(int page = 1, int pageSize = 100, CancellationToken ct = default);
    /// <summary>Creates a new product with the specified details.</summary>
    Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request, CancellationToken ct = default);
    /// <summary>Updates an existing product's details.</summary>
    Task<ProductDetailDto> UpdateProductAsync(Guid id, UpdateProductRequest request, CancellationToken ct = default);
    /// <summary>Deletes a product by its ID.</summary>
    Task DeleteProductAsync(Guid id, CancellationToken ct = default);
}

/// <summary>
/// Contract for product category management with query caching.
/// </summary>
public interface ICategoryService
{
    /// <summary>Gets all product categories.</summary>
    Task<QueryResult<List<CategoryListDto>>> GetCategoriesAsync(CancellationToken ct = default);
    /// <summary>Gets a single category by its ID.</summary>
    Task<QueryResult<CategoryListDto>> GetCategoryAsync(Guid id, CancellationToken ct = default);
    /// <summary>Creates a new product category.</summary>
    Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct = default);
    /// <summary>Updates an existing product category.</summary>
    Task<CategoryListDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request, CancellationToken ct = default);
    /// <summary>Deletes a product category by its ID.</summary>
    Task DeleteCategoryAsync(Guid id, CancellationToken ct = default);
}
