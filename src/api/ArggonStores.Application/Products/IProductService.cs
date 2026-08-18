using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Products;

public interface IProductService
{
    Task<PaginatedResponse<ProductDto>> GetProductsAsync(string? search, int page = 1, int pageSize = 20, Guid? categoryId = null, bool includeInactive = false, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<ProductDto?> GetByBarcodeAsync(string barcode, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<ProductDetailDto?> GetByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<ProductDetailDto> CreateAsync(CreateProductRequest request, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<ProductDetailDto?> UpdateAsync(Guid id, UpdateProductRequest request, Guid? changedByUserId = null, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<bool> SoftDeleteAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<PaginatedResponse<ProductCatalogDto>> GetCatalogAsync(int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, Guid storeId, CancellationToken cancellationToken = default);
    Task<List<ProductDto>> GetTopSellingAsync(Guid? storeId, int count = 9, CancellationToken cancellationToken = default);
}
