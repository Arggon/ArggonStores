using ArggonStores.Application.Common;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Categories;

public class CategoryService : ICategoryService
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDbExceptionInspector _dbExceptionInspector;

    public CategoryService(
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        IDbExceptionInspector dbExceptionInspector)
    {
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _dbExceptionInspector = dbExceptionInspector;
    }

    public async Task<List<CategoryListDto>> GetAllCategoriesAsync(CancellationToken cancellationToken = default)
    {
        var categories = await _categoryRepository.GetAllWithParentNameAsync(cancellationToken);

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

    public async Task<CategoryListDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var categories = await _categoryRepository.GetAllWithParentNameAsync(cancellationToken);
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

    public async Task<CategoryListDto> CreateAsync(CreateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default)
    {
        var name = NormalizeName(request.Name);
        await EnsureWritableAsync(name, request.ParentCategoryId, excludeCategoryId: null, cancellationToken);

        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = name,
            ParentCategoryId = request.ParentCategoryId,
            OwnerType = OwnerType.Store,
            OwnerStoreId = storeId
        };

        await _categoryRepository.AddAsync(category, cancellationToken);
        await SaveOrFailDuplicateAsync(name, cancellationToken);




        return await GetByIdAsync(category.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Category {category.Id} was not readable right after being saved.");
    }

    public async Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default)
    {
        var category = await _categoryRepository.GetByIdAsync(id, cancellationToken);
        if (category is null)
            return null;



        if (!category.IsOwnedBy(storeId))
            throw new CatalogOwnershipException(nameof(Category), id);

        var name = NormalizeName(request.Name);
        await EnsureWritableAsync(name, request.ParentCategoryId, excludeCategoryId: id, cancellationToken);

        category.Name = name;
        category.ParentCategoryId = request.ParentCategoryId;

        await SaveOrFailDuplicateAsync(name, cancellationToken);

        return await GetByIdAsync(category.Id, cancellationToken);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default)
    {
        var categories = await _categoryRepository.GetWithChildrenAsync(cancellationToken);
        var category = categories.FirstOrDefault(c => c.Id == id);

        if (category is null)
            return false;

        if (!category.IsOwnedBy(storeId))
            throw new CatalogOwnershipException(nameof(Category), id);

        if (category.Children.Count > 0)
            throw new CategoryOperationException(
                CategoryErrorCodes.HasSubcategories,
                "Cannot delete category that has subcategories");

        if (category.Products.Count > 0)
            throw new CategoryOperationException(
                CategoryErrorCodes.HasProducts,
                "Cannot delete category that has products");

        _categoryRepository.Remove(category);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }







    private async Task EnsureWritableAsync(
        string name,
        Guid? parentCategoryId,
        Guid? excludeCategoryId,
        CancellationToken cancellationToken)
    {
        if (await _categoryRepository.ExistsWithNameAsync(name, parentCategoryId, excludeCategoryId, cancellationToken))
        {
            throw new CategoryOperationException(
                CategoryErrorCodes.DuplicateName,
                $"A category named '{name}' already exists under the same parent.");
        }

        if (parentCategoryId is { } parentId && !await _categoryRepository.ExistsAsync(parentId, cancellationToken))
        {
            throw new CategoryOperationException(
                CategoryErrorCodes.ParentNotFound,
                $"Parent category with id '{parentId}' was not found.");
        }
    }











    private async Task SaveOrFailDuplicateAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
        {
            throw new CategoryOperationException(
                CategoryErrorCodes.DuplicateName,
                $"A category named '{name}' already exists under the same parent.");
        }
    }






    private static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
            throw new CategoryOperationException(CategoryErrorCodes.NameRequired, "Category name cannot be empty.");

        return trimmed;
    }
}
