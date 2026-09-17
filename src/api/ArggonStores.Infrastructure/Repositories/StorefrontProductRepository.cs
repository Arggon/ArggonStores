using ArggonStores.Application.Common;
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
        Guid? storeId, int page, int pageSize, string? search = null, Guid? categoryId = null, CancellationToken cancellationToken = default)
    {
        var query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive)
            .Where(p => _context.StoreInventories.Any(si =>
                si.ProductId == p.Id && si.Stock > 0 && (!storeId.HasValue || si.StoreId == storeId.Value)));

        if (storeId.HasValue)
        {
            query = query.Where(p => p.StoreProducts.Any(sp => sp.StoreId == storeId.Value && sp.IsActive));
        }

        // Only surface products that have a positive price configured — scoped to
        // the requesting store when one is given, otherwise priceable at any
        // store (marketplace). This MUST run before Skip/Take and before the
        // count so pages are full and TotalCount matches what clients display
        // (bug-pagination-underfills-pages-with-price-filter).
        query = query.Where(p => _context.StoreProductPrices.Any(spp =>
            spp.ProductId == p.Id && spp.Price > 0 && (!storeId.HasValue || spp.StoreId == storeId.Value)));

        if (categoryId.HasValue)
            query = query.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(lower) ||
                (p.Barcode != null && p.Barcode.ToLower().Contains(lower)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip(Pagination.ToSkip(page, pageSize))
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

    /// <summary>
    /// Returns the store's categories that have at least one active product linked
    /// to the store. Only server-translatable predicates are used so the filter
    /// runs fully in SQL.
    /// </summary>
    public async Task<List<Category>> GetCategoriesWithActiveProductsAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _context.Categories
            .AsNoTracking()
            .Where(c => c.Products.Any(p =>
                p.IsActive &&
                p.StoreProducts.Any(sp => sp.StoreId == storeId && sp.IsActive)))
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);
    }
}
