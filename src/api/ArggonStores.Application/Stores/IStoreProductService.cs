using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Stores;

namespace ArggonStores.Application.Stores;

public interface IStoreProductService
{
    Task<List<ProductDto>> GetProductsAsync(Guid storeId);
    Task<List<ProductDto>> SelectProductsAsync(Guid storeId, SelectProductsRequest request);
    Task<bool> RemoveProductAsync(Guid storeId, Guid productId);
}
