using ArggonStores.Application.Categories;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Application.Categories;

public class CategoryService : ICategoryService
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CategoryService(ICategoryRepository categoryRepository, IUnitOfWork unitOfWork)
    {
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<CategoryListDto>> GetAllCategoriesAsync()
    {
        var categories = await _categoryRepository.GetAllWithParentNameAsync();

        return categories
            .OrderBy(c => c.Name)
            .Select(c => new CategoryListDto
            {
                Id = c.Id,
                Name = c.Name,
                ParentCategoryId = c.ParentCategoryId,
                ParentName = c.ParentCategory?.Name,
                ProductCount = c.Products?.Count ?? 0
            })
            .ToList();
    }

    public async Task<CategoryListDto?> GetByIdAsync(Guid id)
    {
        var categories = await _categoryRepository.GetAllWithParentNameAsync();
        var category = categories.FirstOrDefault(c => c.Id == id);

        if (category is null)
            return null;

        return new CategoryListDto
        {
            Id = category.Id,
            Name = category.Name,
            ParentCategoryId = category.ParentCategoryId,
            ParentName = category.ParentCategory?.Name,
            ProductCount = category.Products?.Count ?? 0
        };
    }

    public async Task<CategoryListDto> CreateAsync(CreateCategoryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainValidationException("Category name cannot be empty.");

        if (request.ParentCategoryId.HasValue)
        {
            var parentExists = await _categoryRepository.ExistsAsync(request.ParentCategoryId.Value);
            if (!parentExists)
                throw new DomainValidationException($"Parent category with id '{request.ParentCategoryId}' was not found.");
        }

        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            ParentCategoryId = request.ParentCategoryId
        };

        await _categoryRepository.AddAsync(category);
        await _unitOfWork.SaveChangesAsync();

        return (await GetByIdAsync(category.Id))!;
    }

    public async Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request)
    {
        var category = await _categoryRepository.GetByIdAsync(id);
        if (category is null)
            return null;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainValidationException("Category name cannot be empty.");

        if (request.ParentCategoryId.HasValue)
        {
            var parentExists = await _categoryRepository.ExistsAsync(request.ParentCategoryId.Value);
            if (!parentExists)
                throw new DomainValidationException($"Parent category with id '{request.ParentCategoryId}' was not found.");
        }

        category.Name = request.Name;
        category.ParentCategoryId = request.ParentCategoryId;

        await _unitOfWork.SaveChangesAsync();

        return await GetByIdAsync(category.Id);
    }

    public async Task<(bool success, string? error)> DeleteAsync(Guid id)
    {
        var categories = await _categoryRepository.GetWithChildrenAsync();
        var category = categories.FirstOrDefault(c => c.Id == id);

        if (category is null)
            return (false, null);

        if (category.Children.Count > 0)
            return (false, "Cannot delete category that has subcategories");

        if (category.Products.Count > 0)
            return (false, "Cannot delete category that has products");

        _categoryRepository.Remove(category);
        await _unitOfWork.SaveChangesAsync();

        return (true, null);
    }
}
