using ArggonStores.Application.Products;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Stores;
using ErrorOr;

namespace ArggonStores.Application.Stores;

public interface IStoreProductService
{
    Task<ErrorOr<List<ProductDto>>> GetProductsAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<ErrorOr<List<ProductDto>>> SelectProductsAsync(Guid storeId, SelectProductsRequest request, CancellationToken cancellationToken = default);
    Task<bool> RemoveProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default);
}
