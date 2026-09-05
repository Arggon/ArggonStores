using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

public interface IStoreProductClientService
{
    Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(Guid storeId, CancellationToken ct = default);
    Task AddStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default);
    Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken ct = default);
    Task RemoveStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default);
}
