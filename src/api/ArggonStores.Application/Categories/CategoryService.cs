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

        // Not a reachable state (the row was just committed), but the previous
        // null-forgiving dereference turned it into a NullReferenceException the
        // controller echoed to the user as a 400. Fail as an internal error instead.
        return await GetByIdAsync(category.Id, cancellationToken)
            ?? throw new InvalidOperationException($"Category {category.Id} was not readable right after being saved.");
    }

    public async Task<CategoryListDto?> UpdateAsync(Guid id, UpdateCategoryRequest request, Guid storeId, CancellationToken cancellationToken = default)
    {
        var category = await _categoryRepository.GetByIdAsync(id, cancellationToken);
        if (category is null)
            return null;

        // Issue #729: deny by default; another store's or a Platform category is a 403.
        // TODO(#729): allow a future platform-admin role to manage Platform-owned categories.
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

    /// <summary>
    /// The rules that own a category write, in one place: the name must be present, the
    /// parent must exist, and the name must be free among the category's siblings.
    /// Failures travel as a typed <see cref="CategoryOperationException"/> carrying a
    /// stable <see cref="CategoryErrorCodes"/> identifier, never as free text.
    /// </summary>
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

    /// <summary>
    /// Commits a category write and translates the database backstop for sibling-name
    /// uniqueness (the unique index <c>IX_Categories_ParentCategoryId_SiblingName</c>,
    /// migration <c>AddCategorySiblingNameUniqueIndex</c>) into the same typed
    /// duplicate-name refusal the sibling check above produces. The check-then-insert
    /// window lets two concurrent writes both pass the check; the index makes exactly
    /// one of them commit, and the loser surfaces as the friendly 409 instead of a
    /// raw <see cref="DbUpdateException"/>. A category write touches no other unique
    /// key, so any unique violation here is the sibling-name index.
    /// </summary>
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

    /// <summary>
    /// Normalizes the incoming name to its trimmed form and rejects a blank one, so the
    /// sibling-name rule is decided (and stored) on the same value for every caller:
    /// "Bakery " cannot slip past the check that refuses "bakery".
    /// </summary>
    private static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
            throw new CategoryOperationException(CategoryErrorCodes.NameRequired, "Category name cannot be empty.");

        return trimmed;
    }
}
