using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IProductRepository : IRepository<Product>
{
    Task<Product?> GetByBarcodeAsync(string barcode, CancellationToken cancellationToken = default);
    Task<List<Product>> GetCatalogAsync(CancellationToken cancellationToken = default);
    Task<(List<Product> Items, int TotalCount)> GetCatalogPaginatedAsync(int page, int pageSize, CancellationToken cancellationToken = default);
    Task<List<Product>> GetByIdsAsync(List<Guid> ids, CancellationToken cancellationToken = default);
    Task<(List<Product> Items, int TotalCount)> SearchPaginatedAsync(string? search, int page, int pageSize, Guid? categoryId, bool includeInactive, Guid? storeId, CancellationToken cancellationToken = default);
    Task<List<Product>> GetTopSellingAsync(Guid storeId, int count = 9, CancellationToken cancellationToken = default);
    Task InvalidateProductCacheAsync(CancellationToken cancellationToken = default);
}
