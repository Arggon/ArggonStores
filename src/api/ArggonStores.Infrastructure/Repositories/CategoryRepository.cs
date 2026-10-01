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
        // Sibling-scoped uniqueness: the same display name may exist under a different
        // parent, never twice under the same one. The comparison runs in the database
        // (PostgreSQL lower(), whose UTF-8 collation matches the invariant lowercasing
        // applied here) so every API caller gets the same answer as the stored rows.
        var normalized = name.Trim().ToLowerInvariant();

        var query = _context.Categories
            .AsNoTracking()
            .Where(c => c.Name.ToLower() == normalized);

        // Spelled out instead of relying on `== null` parameter semantics: SQL
        // `column = NULL` is never true, so root siblings (ParentCategoryId NULL) need
        // their own branch or a duplicate root name would slip through.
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
