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
            .Skip((page - 1) * pageSize)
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

    public async Task<bool> ExistsAsync(Guid storeId, Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.StoreProducts
            .AnyAsync(sp => sp.StoreId == storeId && sp.ProductId == productId, cancellationToken);
    }
}
