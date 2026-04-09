using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class CategoryService
{
    private readonly PosDbContext _context;

    public CategoryService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<List<CategoryListDto>> GetAllCategoriesAsync()
    {
        return await _context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryListDto
            {
                Id = c.Id,
                Name = c.Name,
                ParentCategoryId = c.ParentCategoryId,
                ParentName = c.ParentCategory != null ? c.ParentCategory.Name : null,
                ProductCount = c.Products.Count
            })
            .ToListAsync();
    }

    public async Task<CategoryListDto?> GetByIdAsync(Guid id)
    {
        return await _context.Categories
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CategoryListDto
            {
                Id = c.Id,
                Name = c.Name,
                ParentCategoryId = c.ParentCategoryId,
                ParentName = c.ParentCategory != null ? c.ParentCategory.Name : null,
                ProductCount = c.Products.Count
            })
            .FirstOrDefaultAsync();
    }

    public async Task<CategoryListDto> CreateAsync(CreateCategoryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new Exception("Category name cannot be empty.");

        if (request.ParentCategoryId.HasValue)
        {
            var parentExists = await _context.Categories
                .AnyAsync(c => c.Id == request.ParentCategoryId.Value);
            if (!parentExists)
                throw new Exception($"Parent category with id '{request.ParentCategoryId}' was not found.");
        }

        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            ParentCategoryId = request.ParentCategoryId
        };

        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        return (await GetByIdAsync(category.Id))!;
    }

    public async Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category is null)
            return null;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new Exception("Category name cannot be empty.");

        if (request.ParentCategoryId.HasValue)
        {
            var parentExists = await _context.Categories
                .AnyAsync(c => c.Id == request.ParentCategoryId.Value);
            if (!parentExists)
                throw new Exception($"Parent category with id '{request.ParentCategoryId}' was not found.");
        }

        category.Name = request.Name;
        category.ParentCategoryId = request.ParentCategoryId;

        await _context.SaveChangesAsync();

        return await GetByIdAsync(category.Id);
    }

    public async Task<(bool success, string? error)> DeleteAsync(Guid id)
    {
        var category = await _context.Categories
            .Include(c => c.Children)
            .Include(c => c.Products)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (category is null)
            return (false, null);

        if (category.Children.Count > 0)
            return (false, "Cannot delete category that has subcategories");

        if (category.Products.Count > 0)
            return (false, "Cannot delete category that has products assigned");

        _context.Categories.Remove(category);
        await _context.SaveChangesAsync();

        return (true, null);
    }
}
