using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class CategoryRepository : Repository<Category>, ICategoryRepository
{
    public CategoryRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<List<Category>> GetWithChildrenAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Categories
            .AsNoTracking()
            .Include(c => c.Children)
            .Include(c => c.Products)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    public async Task<List<Category>> GetAllWithParentNameAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Categories
            .AsNoTracking()
            .Include(c => c.ParentCategory)
            .Include(c => c.Products)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ExistsWithNameAsync(
        string name,
        Guid? parentCategoryId,
        Guid? excludeCategoryId = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = name.Trim().ToLowerInvariant();

        var query = _context.Categories
            .AsNoTracking()
            .Where(c => c.Name.ToLower() == normalized);

        query = parentCategoryId is { } parentId
            ? query.Where(c => c.ParentCategoryId == parentId)
            : query.Where(c => c.ParentCategoryId == null);

        if (excludeCategoryId is { } excludedId)
        {
            query = query.Where(c => c.Id != excludedId);
        }

        return await query.AnyAsync(cancellationToken);
    }
}
