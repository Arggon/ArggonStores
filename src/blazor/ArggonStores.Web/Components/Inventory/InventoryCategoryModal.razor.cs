using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Components.Inventory;

/// <summary>
/// The inventory page's "Gestionar Categorías" modal — the category manager a manager
/// actually reaches in the running app. Its writes go through the same API rules as the
/// dedicated category screen, so a refusal must be shown, not swallowed: the copy comes
/// from the shared <see cref="CategoryFailureMessage"/> (spec category-manager-142), and
/// a refused write keeps the typed name so it can be corrected and resubmitted.
/// </summary>
public partial class InventoryCategoryModal : ComponentBase
{
    [Inject] private ICategoryService CategoryService { get; set; } = default!;
    [Inject] private ILogger<InventoryCategoryModal> Logger { get; set; } = default!;

    [Parameter] public bool IsOpen { get; set; }
    [Parameter] public List<CategoryListDto> Categories { get; set; } = new();
    [Parameter] public EventCallback OnClose { get; set; }
    [Parameter] public EventCallback OnSuccess { get; set; }

    private string newCategoryName = "";
    private Guid? editingCategoryId;
    private string editCategoryName = "";
    private string categoryError = "";

    // Names the dialog: the visible heading is the title of this surface
    // (same convention as StorefrontWeightModal's titleId).
    private readonly string titleId = $"inventory-category-title-{Guid.NewGuid():N}";

    private async Task HandleClose()
    {
        newCategoryName = "";
        editingCategoryId = null;
        categoryError = "";
        await OnClose.InvokeAsync();
    }

    private async Task CreateCategory()
    {
        if (string.IsNullOrWhiteSpace(newCategoryName)) return;

        categoryError = "";
        try
        {
            await CategoryService.CreateCategoryAsync(new CreateCategoryRequest { Name = newCategoryName });
            newCategoryName = "";
            await OnSuccess.InvokeAsync();
        }
        catch (Exception ex)
        {
            // Surfaced, not swallowed: an API refusal (e.g. a duplicate sibling name)
            // used to leave the manager with a dead button and no explanation.
            Logger.LogWarning(ex, "Failed to create category {CategoryName}", newCategoryName);
            categoryError = CategoryFailureMessage.ForSave(ex);
        }
    }

    private void StartEditCategory(CategoryListDto category)
    {
        editingCategoryId = category.Id;
        editCategoryName = category.Name;
        categoryError = "";
    }

    private async Task SaveCategory(CategoryListDto category)
    {
        if (editingCategoryId == category.Id)
        {
            try
            {
                if (editCategoryName != category.Name && !string.IsNullOrWhiteSpace(editCategoryName))
                {
                    await CategoryService.UpdateCategoryAsync(category.Id, new UpdateCategoryRequest { Name = editCategoryName });
                    await OnSuccess.InvokeAsync();
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Failed to update category {CategoryId}", editingCategoryId);
                categoryError = CategoryFailureMessage.ForSave(ex);
            }
            finally
            {
                editingCategoryId = null;
            }
        }
    }

    private async Task HandleCategoryKey(KeyboardEventArgs e, CategoryListDto category)
    {
        if (e.Key == "Enter")
        {
            await SaveCategory(category);
        }
        else if (e.Key == "Escape")
        {
            editingCategoryId = null;
        }
    }

    private async Task DeleteCategory(Guid id)
    {
        categoryError = "";
        try
        {
            await CategoryService.DeleteCategoryAsync(id);
            await OnSuccess.InvokeAsync();
        }
        catch (Exception ex)
        {
            // A blocked delete (products or subcategories) keeps the row and now says
            // what has to be moved or removed first.
            Logger.LogWarning(ex, "Failed to delete category {CategoryId}", id);
            categoryError = CategoryFailureMessage.ForDelete(ex);
        }
    }
}
