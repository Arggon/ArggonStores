using ArggonStores.Application.DTOs;

namespace ArggonStores.Application.Abstractions;

public interface IStorefrontProductService
{
    Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(string? search, int page, int pageSize, Guid? categoryId, Guid? storeId = null);
    Task<StorefrontProductDto?> GetProductByIdAsync(Guid id, Guid? storeId = null);
}
