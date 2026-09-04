using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Components.Inventory;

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

    private async Task HandleClose()
    {
        newCategoryName = "";
        editingCategoryId = null;
        await OnClose.InvokeAsync();
    }

    private async Task CreateCategory()
    {
        if (string.IsNullOrWhiteSpace(newCategoryName)) return;

        try
        {
            await CategoryService.CreateCategoryAsync(new CreateCategoryRequest { Name = newCategoryName });
            newCategoryName = "";
            await OnSuccess.InvokeAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to create category {CategoryName}", newCategoryName);
        }
    }

    private void StartEditCategory(CategoryListDto category)
    {
        editingCategoryId = category.Id;
        editCategoryName = category.Name;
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
        try
        {
            await CategoryService.DeleteCategoryAsync(id);
            await OnSuccess.InvokeAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to delete category {CategoryId}", id);
        }
    }
}
