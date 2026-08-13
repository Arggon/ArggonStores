using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class StorefrontProductRepository : Repository<Product>, IStorefrontProductRepository
{
    public StorefrontProductRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<(List<Product> Items, int TotalCount)> GetActiveWithStockAsync(
        Guid? storeId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive);

        if (storeId.HasValue)
            query = query.Where(p => p.StoreProducts.Any(sp => sp.StoreId == storeId.Value && sp.IsActive));

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<Product?> GetByIdWithStockAsync(Guid id, Guid? storeId, CancellationToken cancellationToken = default)
    {
        IQueryable<Product> query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Id == id);

        if (storeId.HasValue)
            query = query.Where(p => p.StoreProducts.Any(sp => sp.StoreId == storeId.Value && sp.IsActive));

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<List<Product>> GetActiveByStoreAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.StoreProducts.Any(sp => sp.StoreId == storeId && sp.IsActive))
            .ToListAsync(cancellationToken);
    }
}
