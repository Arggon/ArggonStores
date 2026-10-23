using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreProductRepository : Repository<StoreProduct>, IStoreProductRepository
{
    public StoreProductRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<StoreProduct?> GetByStoreAndProductAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProducts
            .AsNoTracking()
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId, cancellationToken);
    }

    public async Task<(List<StoreProduct> Items, int TotalCount)> GetByStorePaginatedAsync(
        Guid storeId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.StoreProducts
            .AsNoTracking()
            .Where(sp => sp.StoreId == storeId);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Include(sp => sp.Product)
            .OrderByDescending(sp => sp.AddedAt)
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task RemoveProductFromStoreAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        var storeProduct = await _context.StoreProducts
            .FirstOrDefaultAsync(sp => sp.StoreId == storeId && sp.ProductId == productId, cancellationToken);

        if (storeProduct != null)
            _context.StoreProducts.Remove(storeProduct);
    }

    public async Task<List<Guid>> GetActiveProductIdsAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProducts
            .AsNoTracking()
            .Where(sp => sp.StoreId == storeId && sp.IsActive)
            .Select(sp => sp.ProductId)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<StoreProduct>> GetByStoreAndProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
            return [];

        // Not AsNoTracking: callers (StoreProductService.SelectProductsAsync)
        // mutate and call Update on the returned entities.
        return await _context.StoreProducts
            .Where(sp => sp.StoreId == storeId && productIds.Contains(sp.ProductId))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ExistsAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProducts
            .AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId, cancellationToken);
    }

    public async Task<bool> ExistsActiveAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProducts
            .AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId && sp.IsActive, cancellationToken);
    }
}
