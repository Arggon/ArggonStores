using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStoreProductClientService
{
    Task AddStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default);
    Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken ct = default);
}
