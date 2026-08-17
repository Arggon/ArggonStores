using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;

namespace ArggonStores.Application.Products;

public interface IProductService
{
    Task<PaginatedResponse<ProductDto>> GetProductsAsync(string? search, int page = 1, int pageSize = 20, Guid? categoryId = null, bool includeInactive = false, Guid? storeId = null);
    Task<ProductDto?> GetByBarcodeAsync(string barcode, Guid? storeId = null);
    Task<ProductDetailDto?> GetByIdAsync(Guid id, Guid? storeId = null);
    Task<ProductDetailDto> CreateAsync(CreateProductRequest request, Guid? storeId = null);
    Task<ProductDetailDto?> UpdateAsync(Guid id, UpdateProductRequest request, Guid? changedByUserId = null, Guid? storeId = null);
    Task<bool> SoftDeleteAsync(Guid id, Guid? storeId = null);
    Task<List<ProductCatalogDto>> GetCatalogAsync();
    Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, Guid storeId);
    Task<List<ProductDto>> GetTopSellingAsync(Guid? storeId, int count = 9);
}
