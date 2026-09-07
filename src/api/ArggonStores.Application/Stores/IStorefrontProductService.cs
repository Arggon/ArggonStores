
namespace ArggonStores.Application.Stores;

public interface IStorefrontProductService
{
    Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(string? search, int page, int pageSize, Guid? categoryId, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<StorefrontProductDto?> GetProductByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<List<StorefrontCategoryDto>> GetCategoriesAsync(Guid storeId, CancellationToken cancellationToken = default);
}
