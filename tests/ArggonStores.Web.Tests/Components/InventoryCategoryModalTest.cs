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

        Assert.Contains("Gestionar Categorías", cut.Markup);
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
}
