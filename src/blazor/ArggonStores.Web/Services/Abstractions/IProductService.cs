
namespace ArggonStores.Web.Services.Abstractions;





public interface IProductService
{

    Task<QueryResult<PaginatedResponse<ProductDto>>> GetProductsAsync(
        int page = 1, int pageSize = 20, string? search = null, string? categoryId = null,
        CancellationToken ct = default);

    Task<QueryResult<ProductDto>> GetProductByBarcodeAsync(string barcode, CancellationToken ct = default);

    Task<QueryResult<ProductDto>> GetProductAsync(Guid id, CancellationToken ct = default);

    Task<QueryResult<List<ProductDto>>> GetTopSellingAsync(CancellationToken ct = default);

    Task<QueryResult<PaginatedResponse<ProductCatalogDto>>> GetCatalogAsync(int page = 1, int pageSize = 100, CancellationToken ct = default);

    Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request, CancellationToken ct = default);

    Task<ProductDetailDto> UpdateProductAsync(Guid id, UpdateProductRequest request, CancellationToken ct = default);

    Task DeleteProductAsync(Guid id, CancellationToken ct = default);
}




public interface ICategoryService
{

    Task<QueryResult<List<CategoryListDto>>> GetCategoriesAsync(CancellationToken ct = default);

    Task<QueryResult<CategoryListDto>> GetCategoryAsync(Guid id, CancellationToken ct = default);

    Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct = default);

    Task<CategoryListDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request, CancellationToken ct = default);

    Task DeleteCategoryAsync(Guid id, CancellationToken ct = default);
}
