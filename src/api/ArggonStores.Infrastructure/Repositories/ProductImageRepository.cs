using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

/// <summary>
/// PostgreSQL-backed product images. Bytes are only materialized on the serving path
/// (<see cref="GetContentAsync"/>) and on the tracked ordered-replace path; product
/// read paths use reference projections instead.
/// </summary>
public class ProductImageRepository : IProductImageRepository
{
    private readonly PosDbContext _context;

    public ProductImageRepository(PosDbContext context)
    {
        _context = context;
    }

    public async Task<List<ProductImageReference>> GetReferencesByProductIdsAsync(
        List<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
            return [];

        return await _context.ProductImages
            .AsNoTracking()
            .Where(i => productIds.Contains(i.ProductId))
            .OrderBy(i => i.ProductId)
            .ThenBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new ProductImageReference(i.Id, i.ProductId, i.ContentType, i.SortOrder))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ProductImage>> GetByProductIdAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        return await _context.ProductImages
            .Where(i => i.ProductId == productId)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<ProductImageContent?> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default)
    {
        return await _context.ProductImages
            .AsNoTracking()
            .Where(i => i.Id == imageId)
            .Select(i => new ProductImageContent(i.Id, i.ContentType, i.Data))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task AddAsync(ProductImage image, CancellationToken cancellationToken = default)
    {
        await _context.ProductImages.AddAsync(image, cancellationToken);
    }

    public void RemoveRange(IEnumerable<ProductImage> images)
    {
        _context.ProductImages.RemoveRange(images);
    }
}
