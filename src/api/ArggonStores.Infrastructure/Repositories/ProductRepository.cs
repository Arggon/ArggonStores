using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Infrastructure.Repositories;

public class ProductRepository : Repository<Product>, IProductRepository
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<ProductRepository> _logger;
    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60)
    };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };
    private const string CatalogCacheKey = "cache:products:catalog";
    private const string AllCacheKey = "cache:products:all";

    private const int MaxWriteAttempts = 3; // initial attempt + 2 retries
    private static readonly TimeSpan WriteRetryBaseDelay = TimeSpan.FromMilliseconds(50);

    public ProductRepository(PosDbContext context, IDistributedCache cache, ILogger<ProductRepository>? logger = null) : base(context)
    {
        _cache = cache;
        _logger = logger ?? NullLogger<ProductRepository>.Instance;
    }

    /// <summary>
    /// Fail-open cache read (specs/catalog-caching-028): when the distributed cache
    /// is unavailable (connection failure, timeout, Redis outage) the read degrades
    /// to the database source of truth instead of failing the request.
    /// </summary>
    private async Task<string?> TryGetStringAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await _cache.GetStringAsync(key, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Distributed cache read failed for key {CacheKey}; degrading to database", key);
            return null;
        }
    }

    /// <summary>
    /// Best-effort cache write (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure):
    /// consistent with the fail-open read pattern (specs/catalog-caching-028), a cache
    /// outage must not fail a request whose database work already succeeded. Retries a
    /// bounded number of times, then logs an alert-worthy Error — the entry will not be
    /// cached, so subsequent reads keep hitting the database until the next successful
    /// write (entry TTL 60 seconds).
    /// </summary>
    private async Task TrySetAsync(string key, string value, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _cache.SetStringAsync(key, value, CacheOptions, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= MaxWriteAttempts)
                {
                    _logger.LogError(ex,
                        "Distributed cache write failed for key {CacheKey} after {Attempts} attempts; the database result remains authoritative but it will not be cached and subsequent reads will hit the database again (entry TTL 60 seconds)",
                        key, attempt);
                    return;
                }

                await Task.Delay(WriteRetryBaseDelay * attempt, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Best-effort cache invalidation (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure):
    /// callers invalidate only after their product mutation has committed, so throwing here
    /// would fail an already-committed operation without un-staling the cache either way.
    /// Retries a bounded number of times, then logs an alert-worthy Error: clients may serve
    /// stale catalog data until the entries expire (60 seconds TTL) or the next successful
    /// invalidation.
    /// </summary>
    private async Task TryRemoveAsync(string key, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _cache.RemoveAsync(key, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= MaxWriteAttempts)
                {
                    _logger.LogError(ex,
                        "Distributed cache invalidation failed for key {CacheKey} after {Attempts} attempts; the committed mutation remains but clients may serve stale data until the entry expires (60 seconds TTL) or the next successful invalidation",
                        key, attempt);
                    return;
                }

                await Task.Delay(WriteRetryBaseDelay * attempt, CancellationToken.None);
            }
        }
    }

    public async Task<List<Product>> GetTopSellingAsync(Guid storeId, int count = 9, CancellationToken cancellationToken = default)
    {
        var today = DateTime.UtcNow.Date;

        // Top selling products from today's sales
        var topProductIds = await _context.SaleItems
            .Where(si => si.Sale.CreatedAt >= today && si.Sale.StoreId == storeId)
            .GroupBy(si => si.ProductId)
            .OrderByDescending(g => g.Sum(si => si.Quantity))
            .Take(count)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);

        var result = new List<Product>(count);

        if (topProductIds.Count > 0)
        {
            var topProducts = await _context.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Where(p => topProductIds.Contains(p.Id))
                .ToListAsync(cancellationToken);

            result.AddRange(topProductIds
                .Select(id => topProducts.FirstOrDefault(p => p.Id == id))
                .Where(p => p != null)!);
        }

        // Fill remaining slots with fallback products (lowest IDs linked to this store)
        if (result.Count < count)
        {
            var existingIds = result.Select(p => p.Id).ToHashSet();
            var fallbackProducts = await _context.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Where(p => !existingIds.Contains(p.Id)
                    && p.StoreProducts.Any(sp => sp.StoreId == storeId)
                    && p.IsActive)
                .OrderBy(p => p.Id)
                .Take(count - result.Count)
                .ToListAsync(cancellationToken);

            result.AddRange(fallbackProducts);
        }

        return result;
    }

    public async Task<Product?> GetByBarcodeAsync(string barcode, CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Barcode == barcode, cancellationToken);
    }

    public async Task<List<Product>> GetByIdsAsync(List<Guid> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return [];

        return await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => ids.Contains(p.Id))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Store-scoped, lightweight projection (issue #51): only <c>Id</c> and
    /// <c>UnitType</c> are selected (no aggregate materialization), and the
    /// result is restricted to active products linked to the store through an
    /// active <c>StoreProduct</c>, mirroring the upsert path's availability
    /// semantics.
    /// </summary>
    public async Task<List<ProductUnitType>> GetUnitTypesByProductIdsAsync(Guid storeId, List<Guid> productIds, CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
            return [];

        return await _context.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .Where(p => p.StoreProducts.Any(sp => sp.StoreId == storeId && sp.IsActive))
            .Select(p => new ProductUnitType(p.Id, p.UnitType))
            .ToListAsync(cancellationToken);
    }

    public override async Task<List<Product>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var cached = await TryGetStringAsync(AllCacheKey, cancellationToken);
        if (cached is not null)
        {
            var products = JsonSerializer.Deserialize<List<Product>>(cached);
            if (products is not null)
                return products;
        }

        var result = await base.GetAllAsync(cancellationToken);
        var serialized = JsonSerializer.Serialize(result, JsonOptions);
        await TrySetAsync(AllCacheKey, serialized, cancellationToken);
        return result;
    }

    public async Task<List<Product>> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        var cached = await TryGetStringAsync(CatalogCacheKey, cancellationToken);
        if (cached is not null)
        {
            var products = JsonSerializer.Deserialize<List<Product>>(cached);
            if (products is not null)
                return products;
        }

        var result = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive)
            .ToListAsync(cancellationToken);

        var serialized = JsonSerializer.Serialize(result, JsonOptions);
        await TrySetAsync(CatalogCacheKey, serialized, cancellationToken);
        return result;
    }

    public async Task<(List<Product> Items, int TotalCount)> GetCatalogPaginatedAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        // Design decision (openspec specs/catalog-caching + design D5): the catalog is a
        // global, rarely-changing list that is already cached in full. Paginating from the
        // cached list avoids a per-page DB load; acceptable while the global catalog stays
        // small. Revisit with a server-side paging query if the catalog grows large.
        var catalog = await GetCatalogAsync(cancellationToken);
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, pageSize);

        var ordered = catalog
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .ToList();

        var items = ordered
            .Skip(Pagination.ToSkip(normalizedPage, normalizedPageSize))
            .Take(normalizedPageSize)
            .ToList();

        return (items, ordered.Count);
    }

    public async Task InvalidateProductCacheAsync(CancellationToken cancellationToken = default)
    {
        await TryRemoveAsync(CatalogCacheKey, cancellationToken);
        await TryRemoveAsync(AllCacheKey, cancellationToken);
    }

    public async Task<(List<Product> Items, int TotalCount)> SearchPaginatedAsync(
        string? search, int page, int pageSize, Guid? categoryId, bool includeInactive, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .AsQueryable();

        if (!includeInactive)
            query = query.Where(p => p.IsActive);

        if (categoryId.HasValue)
            query = query.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchPattern = $"%{search}%";
            query = query.Where(p =>
                EF.Functions.ILike(p.Name, searchPattern) ||
                (p.Barcode != null && EF.Functions.ILike(p.Barcode, searchPattern)));

            query = query.OrderByDescending(p => EF.Functions.ILike(p.Name, $"{search}%") ? 2
                                            : EF.Functions.ILike(p.Name, $"%{search}%") ? 1 : 0)
                         .ThenBy(p => p.Name);
        }
        else
        {
            query = query.OrderBy(p => p.Name);
        }

        if (storeId.HasValue)
            query = query.Where(p => p.StoreProducts.Any(sp => sp.StoreId == storeId.Value && sp.IsActive));

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Skip(Pagination.ToSkip(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
