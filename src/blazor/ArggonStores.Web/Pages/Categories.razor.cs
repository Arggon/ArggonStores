using ArggonStores.Shared.Inventory;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Pages;

/// <summary>
/// Code-behind for the manager's category screen (spec category-manager-142). It owns
/// the user-facing half of the write rules: every failure is rendered as an actionable
/// sentence in the UI's language — never a raw body, a reason phrase or a .NET message,
/// via the shared <see cref="CategoryFailureMessage"/> — and the form stays open so a
/// refused write can be corrected and resubmitted.
/// </summary>
public partial class Categories : ComponentBase
{
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private ILogger<Categories> Logger { get; set; } = default!;

    private List<CategoryListDto> categories = new();
    private bool isLoading = true;

    // The list could not be read: rendered in place of the list, with a retry. Kept
    // apart from actionError because it invalidates the whole view, not one action.
    private string? loadError;
    // A delete (or a post-save refresh) failed: the list is still valid, so the message
    // rides above it as a banner.
    private string? actionError;

    // Form state
    private bool showForm = false;
    private CategoryListDto? editingCategory;
    private string formName = "";
    private string formParentId = "";
    private string formError = "";
    private bool isSaving = false;

    private List<CategoryListDto> parentOptions => categories
        .Where(c => editingCategory == null || c.Id != editingCategory.Id)
        .ToList();

    protected override async Task OnInitializedAsync()
    {
        await LoadCategories();
    }

    private async Task LoadCategories()
    {
        isLoading = true;
        try
        {
            var result = await CategoryService.GetCategoriesAsync();

            // The query cache reports failures as a QueryResult instead of rethrowing,
            // so reading .Data alone used to render "Aún no hay categorías" as if the
            // store were empty: a failed load was indistinguishable from an empty one.
            if (result.IsError || result.Data is null)
            {
                categories = new();
                loadError = CategoryFailureMessage.LoadFailed;
                return;
            }

            categories = result.Data;
            loadError = null;
            actionError = null;
        }
        catch (Exception ex)
        {
            // Transport-level failure that escaped the cache's retry loop.
            Logger.LogError(ex, "Failed to load the category list");
            categories = new();
            loadError = CategoryFailureMessage.LoadFailed;
        }
        finally
        {
            isLoading = false;
        }
    }

    private void OpenCreateForm()
    {
        editingCategory = null;
        formName = "";
        formParentId = "";
        formError = "";
        actionError = null;
        showForm = true;
    }

    private void OpenEditForm(CategoryListDto category)
    {
        editingCategory = category;
        formName = category.Name;
        formParentId = category.ParentCategoryId?.ToString() ?? "";
        formError = "";
        actionError = null;
        showForm = true;
    }

    private void CancelForm()
    {
        showForm = false;
        editingCategory = null;
        formName = "";
        formParentId = "";
        formError = "";
    }

    private async Task HandleSubmit()
    {
        var trimmedName = formName.Trim();
        if (string.IsNullOrEmpty(trimmedName))
        {
            formError = "El nombre de la categoría es requerido";
            return;
        }

        formError = "";
        actionError = null;
        isSaving = true;
        try
        {
            var parentId = string.IsNullOrEmpty(formParentId) ? (Guid?)null : Guid.Parse(formParentId);

            if (editingCategory != null)
            {
                var updatePayload = new UpdateCategoryRequest
                {
                    Name = trimmedName,
                    ParentCategoryId = parentId
                };
                await CategoryService.UpdateCategoryAsync(editingCategory.Id, updatePayload);
            }
            else
            {
                var payload = new CreateCategoryRequest
                {
                    Name = trimmedName,
                    ParentCategoryId = parentId
                };
                await CategoryService.CreateCategoryAsync(payload);
            }

            // Only a saved write closes the form: a rejected one keeps the typed values
            // and the form on screen so it can be corrected and resubmitted.
            CancelForm();
            await LoadCategories();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to save category {CategoryName}", trimmedName);
            formError = CategoryFailureMessage.ForSave(ex);
        }
        finally
        {
            isSaving = false;
        }
    }

    private async Task HandleDelete(Guid id)
    {
        if (!await JSRuntime.InvokeAsync<bool>("confirm", "¿Estás seguro de que quieres eliminar esta categoría?"))
        {
            return;
        }

        actionError = null;
        try
        {
            await CategoryService.DeleteCategoryAsync(id);
            await LoadCategories();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to delete category {CategoryId}", id);
            actionError = CategoryFailureMessage.ForDelete(ex);
        }
    }
}
