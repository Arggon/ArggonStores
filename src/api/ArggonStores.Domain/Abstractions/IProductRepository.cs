using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

/// <summary>
/// Lightweight projection of a product's unit type, scoped to a store.
/// Used by read paths (e.g. cart GET) that only need <c>UnitType</c> and must
/// not load full <see cref="Product"/> aggregates (issue #51).
/// </summary>
public sealed record ProductUnitType(Guid ProductId, UnitType UnitType);

public interface IProductRepository : IRepository<Product>
{
    Task<Product?> GetByBarcodeAsync(string barcode, CancellationToken cancellationToken = default);
    Task<List<Product>> GetCatalogAsync(CancellationToken cancellationToken = default);
    Task<(List<Product> Items, int TotalCount)> GetCatalogPaginatedAsync(int page, int pageSize, CancellationToken cancellationToken = default);
    Task<List<Product>> GetByIdsAsync(List<Guid> ids, CancellationToken cancellationToken = default);
    /// <summary>
    /// Returns the unit types of the given products, restricted to products that
    /// are active and linked to <paramref name="storeId"/> via an active
    /// <c>StoreProduct</c>. Products deleted, deactivated, or delisted from the
    /// store are simply absent from the result (no error).
    /// </summary>
    Task<List<ProductUnitType>> GetUnitTypesByProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default);
    Task<(List<Product> Items, int TotalCount)> SearchPaginatedAsync(string? search, int page, int pageSize, Guid? categoryId, bool includeInactive, Guid? storeId, CancellationToken cancellationToken = default);
    Task<List<Product>> GetTopSellingAsync(Guid storeId, int count = 9, CancellationToken cancellationToken = default);
    Task InvalidateProductCacheAsync(CancellationToken cancellationToken = default);
}
