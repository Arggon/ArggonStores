using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using ArggonStores.Web.Components.Inventory;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class InventoryCategoryModalTest : BunitContext
{
    private readonly Mock<ICategoryService> _categoryService;

    public InventoryCategoryModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _categoryService = new Mock<ICategoryService>();

        Services.AddSingleton(_categoryService.Object);
    }

    private static List<CategoryListDto> MakeCategories()
    {
        return new List<CategoryListDto>
        {
            new() { Id = Guid.NewGuid(), Name = "Frutas" },
            new() { Id = Guid.NewGuid(), Name = "Verduras" },
            new() { Id = Guid.NewGuid(), Name = "Lácteos" },
        };
    }

    [Fact]
    public void Renders_WhenIsOpen()
    {
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories()));

        Assert.Contains("Gestionar categorías", cut.Markup);
    }

    [Fact]
    public void Open_Inputs_HaveAccessibleNamesBeyondTheirPlaceholders()
    {
        var categories = MakeCategories();
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, categories));

        var newName = cut.Find("[data-testid='category-modal-name']");
        Assert.Equal("Nombre de la nueva categoría", newName.GetAttribute("aria-label"));
        Assert.Equal("Nueva categoría...", newName.GetAttribute("placeholder"));

        cut.FindAll("[data-testid='category-modal-edit']").First().Click();

        var editName = cut.Find("input[autofocus]");
        Assert.Equal($"Editar nombre de {categories[0].Name}", editName.GetAttribute("aria-label"));
    }

    [Fact]
    public void DisplaysCategoryList()
    {
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories()));

        Assert.Contains("Frutas", cut.Markup);
        Assert.Contains("Verduras", cut.Markup);
        Assert.Contains("Lácteos", cut.Markup);
    }

    [Fact]
    public void CreateCategory_CallsCategoryService()
    {
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CategoryListDto { Id = Guid.NewGuid(), Name = "Bebidas" });

        bool successFired = false;
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories())
            .Add(c => c.OnSuccess, EventCallback.Factory.Create(this, () => successFired = true)));

        cut.Find("input[type='text']").Change("Bebidas");
        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar")).Click();

        _categoryService.Verify(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.True(successFired);
    }

    [Fact]
    public void ClickingClose_FiresOnClose()
    {
        bool closed = false;
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories())
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find("button[class*='hover:text-on-surface']").Click();

        Assert.True(closed);
    }


    private static ApiException CodedFailure(HttpStatusCode status, string code, string detail) =>
        new((int)status,
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["type"] = "about:blank",
                ["title"] = "Bad Request",
                ["status"] = (int)status,
                ["detail"] = detail,
                ["code"] = code
            }),
            status.ToString());

    private static string ModalError(IRenderedComponent<InventoryCategoryModal> cut) =>
        cut.Find("[data-testid='category-modal-error']").TextContent.Trim();

    [Fact]
    public void CreateCategory_DuplicateName_ShowsActionableCopy_AndKeepsTheTypedName()
    {
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.Conflict, CategoryErrorCodes.DuplicateName,
                "A category named 'Frutas' already exists under the same parent."));

        bool successFired = false;
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories())
            .Add(c => c.OnSuccess, EventCallback.Factory.Create(this, () => successFired = true)));

        cut.Find("[data-testid='category-modal-name']").Change("Frutas");
        cut.Find("[data-testid='category-modal-add']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='category-modal-error']")));
        Assert.Contains("Ya existe una categoría con ese nombre", ModalError(cut));
        Assert.DoesNotContain("already exists", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Frutas", (cut.Find("[data-testid='category-modal-name']") as IElement)!.GetAttribute("value"));
        Assert.False(successFired);
    }

    [Fact]
    public void CreateCategory_UncodedRejection_ShowsGenericCopy_NotTheServerBody()
    {
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(400,
                "{\"title\":\"Bad Request\",\"detail\":\"Npgsql.PostgresException: 23505\"}", "Bad Request"));

        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories()));

        cut.Find("[data-testid='category-modal-name']").Change("Congelados");
        cut.Find("[data-testid='category-modal-add']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='category-modal-error']")));
        Assert.Equal("No se pudo guardar la categoría. Revisá los datos e intentá de nuevo.", ModalError(cut));
        Assert.DoesNotContain("Npgsql", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Bad Request", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DeleteCategory_BlockedByProducts_ExplainsHowToUnblock_AndKeepsTheRow()
    {
        var categories = MakeCategories();
        var target = categories[0];
        _categoryService
            .Setup(s => s.DeleteCategoryAsync(target.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.BadRequest, CategoryErrorCodes.HasProducts,
                "Cannot delete category that has products"));

        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, categories));

        cut.Find($"[data-testid='category-modal-row-{target.Id}'] [data-testid='category-modal-delete']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='category-modal-error']")));
        Assert.Contains("productos asignados", ModalError(cut));
        Assert.DoesNotContain("Cannot delete category", cut.Markup, StringComparison.Ordinal);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid='category-modal-row-{target.Id}']")));
    }

    [Fact]
    public void DeleteCategory_BlockedBySubcategories_ExplainsHowToUnblock()
    {
        var categories = MakeCategories();
        var target = categories[1];
        _categoryService
            .Setup(s => s.DeleteCategoryAsync(target.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.BadRequest, CategoryErrorCodes.HasSubcategories,
                "Cannot delete category that has subcategories"));

        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, categories));

        cut.Find($"[data-testid='category-modal-row-{target.Id}'] [data-testid='category-modal-delete']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='category-modal-error']")));
        Assert.Contains("subcategorías", ModalError(cut));
    }

    [Fact]
    public void DeleteCategory_UncodedFailure_ShowsGenericCopy_NotTheServerBody()
    {
        var categories = MakeCategories();
        var target = categories[0];
        _categoryService
            .Setup(s => s.DeleteCategoryAsync(target.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(500, "{\"error\":\"An error occurred\"}", "Internal Server Error"));

        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, categories));

        cut.Find($"[data-testid='category-modal-row-{target.Id}'] [data-testid='category-modal-delete']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='category-modal-error']")));
        Assert.Equal("No se pudo eliminar la categoría. Intentá de nuevo.", ModalError(cut));
        Assert.DoesNotContain("An error occurred", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void RenameCategory_DuplicateName_ShowsActionableCopy()
    {
        var categories = MakeCategories();
        var target = categories[0];
        _categoryService
            .Setup(s => s.UpdateCategoryAsync(target.Id, It.IsAny<UpdateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(CodedFailure(HttpStatusCode.Conflict, CategoryErrorCodes.DuplicateName,
                "A category named 'Lácteos' already exists under the same parent."));

        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, categories));

        cut.Find($"[data-testid='category-modal-row-{target.Id}'] [data-testid='category-modal-edit']").Click();
        cut.Find("input[autofocus]").Change("Lácteos");
        cut.Find("input[autofocus]").Blur();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='category-modal-error']")));
        Assert.Contains("Ya existe una categoría con ese nombre", ModalError(cut));
    }

    [Fact]
    public void SuccessfulCreate_FiresSuccess_AndShowsNoError()
    {
        _categoryService
            .Setup(s => s.CreateCategoryAsync(It.IsAny<CreateCategoryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CategoryListDto { Id = Guid.NewGuid(), Name = "Bebidas" });

        bool successFired = false;
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories())
            .Add(c => c.OnSuccess, EventCallback.Factory.Create(this, () => successFired = true)));

        cut.Find("[data-testid='category-modal-name']").Change("Bebidas");
        cut.Find("[data-testid='category-modal-add']").Click();

        cut.WaitForAssertion(() => Assert.True(successFired));
        Assert.Empty(cut.FindAll("[data-testid='category-modal-error']"));
    }


    [Fact]
    public void Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories()));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Gestionar categorías", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories()));

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.IsOpen, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Escape_FromDocumentListener_Closes()
    {
        bool closed = false;
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories())
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.True(closed);
    }

    [Fact]
    public void BackdropClick_Closes()
    {
        bool closed = false;
        var cut = Render<InventoryCategoryModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Categories, MakeCategories())
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        cut.Find(".backdrop-blur-md").Click();

        Assert.True(closed);
    }
}
