using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for product catalog management with query caching.
/// Covers CRUD operations, barcode lookup, and catalog listings.
/// </summary>
public interface IProductService
{
    /// <summary>Gets a paginated list of products, optionally filtered by search term and category.</summary>
    Task<QueryResult<PaginatedResponse<ProductDto>>> GetProductsAsync(
        int page = 1, int pageSize = 20, string? search = null, string? categoryId = null);
    /// <summary>Looks up a product by its barcode.</summary>
    Task<QueryResult<ProductDto>> GetProductByBarcodeAsync(string barcode);
    /// <summary>Gets a single product by its ID.</summary>
    Task<QueryResult<ProductDto>> GetProductAsync(string id);
    /// <summary>Gets the top-selling products for the current store.</summary>
    Task<QueryResult<List<ProductDto>>> GetTopSellingAsync();
    /// <summary>Gets the full product catalog for the current store.</summary>
    Task<QueryResult<List<ProductDto>>> GetCatalogAsync();
    /// <summary>Creates a new product with the specified details.</summary>
    Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request);
    /// <summary>Updates an existing product's details.</summary>
    Task<ProductDetailDto> UpdateProductAsync(string id, UpdateProductRequest request);
    /// <summary>Deletes a product by its ID.</summary>
    Task DeleteProductAsync(string id);
}

/// <summary>
/// Contract for product category management with query caching.
/// </summary>
public interface ICategoryService
{
    /// <summary>Gets all product categories.</summary>
    Task<QueryResult<List<CategoryListDto>>> GetCategoriesAsync();
    /// <summary>Gets a single category by its ID.</summary>
    Task<QueryResult<CategoryListDto>> GetCategoryAsync(string id);
    /// <summary>Creates a new product category.</summary>
    Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request);
    /// <summary>Updates an existing product category.</summary>
    Task<CategoryListDto> UpdateCategoryAsync(string id, UpdateCategoryRequest request);
    /// <summary>Deletes a product category by its ID.</summary>
    Task DeleteCategoryAsync(string id);
}
