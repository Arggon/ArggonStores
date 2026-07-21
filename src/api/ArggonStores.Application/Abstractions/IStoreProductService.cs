using ArggonStores.Shared;
using ArggonStores.Application.DTOs;

namespace ArggonStores.Application.Abstractions;

public interface IStoreProductService
{
    Task<List<ProductDto>> GetProductsAsync(Guid storeId);
    Task<List<ProductDto>> SelectProductsAsync(Guid storeId, SelectProductsRequest request);
    Task<bool> RemoveProductAsync(Guid storeId, Guid productId);
}
