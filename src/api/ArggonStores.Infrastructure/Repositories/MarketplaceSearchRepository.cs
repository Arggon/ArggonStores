using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class MarketplaceSearchRepository : IMarketplaceSearchRepository
{
    private readonly PosDbContext _context;

    public MarketplaceSearchRepository(PosDbContext context)
    {
        _context = context;
    }

    public async Task<MarketplacePaginatedResult> SearchAsync(string query, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, pageSize);
        // Use ILIKE (not LOWER(name) LIKE) on PostgreSQL so the pg_trgm GIN index
        // (IX_Products_Name_Trgm) is usable. The InMemory provider cannot translate
        // ILIKE, so tests fall back to a ToLower().Contains() filter.
        var lowerSearch = query.ToLower();
        var searchPattern = $"%{query}%";

        // Products available in at least one active store with stock > 0 and price > 0.
        var qualifyingProductIds = _context.StoreProducts
            .Join(_context.StoreInventories,
                sp => new { sp.StoreId, sp.ProductId },
                si => new { si.StoreId, si.ProductId },
                (sp, si) => new { sp, si })
            .Join(_context.StoreProductPrices,
                x => new { x.sp.StoreId, x.sp.ProductId },
                pr => new { pr.StoreId, pr.ProductId },
                (x, pr) => new { x.sp, x.si, pr })
            .Join(_context.Stores,
                x => x.sp.StoreId,
                st => st.Id,
                (x, st) => new { x.sp, x.si, x.pr, st })
            .Where(x => x.sp.IsActive && x.st.IsActive && x.si.Stock > 0 && x.pr.Price > 0)
            .Select(x => x.sp.ProductId)
            .Distinct();

        var productQuery = _context.Products
            .AsNoTracking()
            .Where(p => p.IsActive && qualifyingProductIds.Contains(p.Id));
        productQuery = ApplyNameFilter(productQuery, searchPattern, lowerSearch);

        var totalCount = await productQuery.CountAsync(cancellationToken);

        var pageProducts = await productQuery
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);

        if (pageProducts.Count == 0)
            return new MarketplacePaginatedResult { Items = [], TotalCount = totalCount };

        var productIds = pageProducts.Select(p => p.Id).ToList();

        var storeHits = await (
            from sp in _context.StoreProducts
            join si in _context.StoreInventories
                on new { sp.StoreId, sp.ProductId } equals new { si.StoreId, si.ProductId }
            join pr in _context.StoreProductPrices
                on new { sp.StoreId, sp.ProductId } equals new { pr.StoreId, pr.ProductId }
            join st in _context.Stores on sp.StoreId equals st.Id
            where sp.IsActive && st.IsActive && si.Stock > 0 && pr.Price > 0 && productIds.Contains(sp.ProductId)
            select new MarketplaceStoreQueryItem
            {
                ProductId = sp.ProductId,
                StoreId = st.Id,
                StoreName = st.Name,
                Subdomain = st.Subdomain,
                Stock = si.Stock,
                Price = pr.Price,
                Latitude = st.Latitude,
                Longitude = st.Longitude
            })
            .ToListAsync(cancellationToken);

        var storesByProduct = storeHits
            .GroupBy(h => h.ProductId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var items = pageProducts
            .Select(p => storesByProduct.TryGetValue(p.Id, out var stores)
                ? new MarketplaceSearchQueryItem
                {
                    ProductId = p.Id,
                    ProductName = p.Name,
                    Barcode = p.Barcode,
                    UnitType = p.UnitType.ToString(),
                    Stores = stores
                }
                : null)
            .Where(i => i != null)
            .Cast<MarketplaceSearchQueryItem>()
            .ToList();

        return new MarketplacePaginatedResult { Items = items, TotalCount = totalCount };
    }

    public async Task<List<MarketplaceStoreQueryItem>> GetProductStoresAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var isActiveProduct = await _context.Products
            .AsNoTracking()
            .AnyAsync(p => p.Id == productId && p.IsActive, cancellationToken);

        if (!isActiveProduct)
            return [];

        return await (
            from sp in _context.StoreProducts
            join si in _context.StoreInventories
                on new { sp.StoreId, sp.ProductId } equals new { si.StoreId, si.ProductId }
            join pr in _context.StoreProductPrices
                on new { sp.StoreId, sp.ProductId } equals new { pr.StoreId, pr.ProductId }
            join st in _context.Stores on sp.StoreId equals st.Id
            where sp.ProductId == productId && sp.IsActive && st.IsActive && si.Stock > 0 && pr.Price > 0
            select new MarketplaceStoreQueryItem
            {
                ProductId = sp.ProductId,
                StoreId = st.Id,
                StoreName = st.Name,
                Subdomain = st.Subdomain,
                Stock = si.Stock,
                Price = pr.Price,
                Latitude = st.Latitude,
                Longitude = st.Longitude
            })
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Product> ApplyNameFilter(IQueryable<Product> query, string searchPattern, string lowerSearch)
    {
        // ILIKE translates to PostgreSQL ILIKE so the pg_trgm GIN index
        // (IX_Products_Name_Trgm) is usable. The InMemory provider cannot translate
        // ILIKE (throws on client-evaluation), so fall back to a ToLower().Contains()
        // filter to keep unit/integration tests runnable on InMemory.
        return _context.Database.IsRelational()
            ? query.Where(p => EF.Functions.ILike(p.Name, searchPattern))
            : query.Where(p => p.Name.ToLower().Contains(lowerSearch));
    }
}
