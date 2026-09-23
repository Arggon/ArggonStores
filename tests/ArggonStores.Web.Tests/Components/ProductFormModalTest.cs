using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Decimal assertions here rely on the invariant culture fixed process-wide by
/// TestCulture.NormalizeToInvariantCulture.
/// </summary>
public class ProductFormModalTest : BunitContext
{
    private const string StoreId = "11111111-1111-1111-1111-111111111111";

    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;
    private readonly Mock<IStoreProductClientService> _storeProductService;
    private readonly Mock<IStoreInventoryClientService> _inventoryService;
    private readonly Mock<IAuthState> _authState;
    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;

    public ProductFormModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _productService = new Mock<IProductService>();
        _categoryService = new Mock<ICategoryService>();
        _storeProductService = new Mock<IStoreProductClientService>();
        _inventoryService = new Mock<IStoreInventoryClientService>();
        _authState = new Mock<IAuthState>();
        _keyboardShortcutService = new Mock<IKeyboardShortcutService>();

        _authState.SetupGet(x => x.StoreId).Returns(StoreId);
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<CategoryListDto>>(
                new List<CategoryListDto> { new() { Id = Guid.NewGuid(), Name = "Frutas" } },
                false, false, null, false));
        _keyboardShortcutService
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>?>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton(_storeProductService.Object);
        Services.AddSingleton(_inventoryService.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_keyboardShortcutService.Object);
    }

    // Legacy local pinned name/price/stock and a fresh CategoryId per call — the
    // named args keep the built ProductDto byte-identical (task-issue-36).
    private static ProductDto MakeProduct(decimal stock = 85m, string unitType = "Unit")
        => CatalogTestFixtures.MakeProduct(name: "Manzanas", price: 5m, stock: stock, unitType: unitType, categoryId: Guid.NewGuid());

    private void Submit()
    {
        var form = Cut!.Find("form");
        form.Submit();
    }

    private Bunit.IRenderedComponent<ProductFormModal>? Cut;

    [Fact]
    public void Shown_RendersDialogSemantics_WithModeSpecificTitle()
    {
        var product = MakeProduct();
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        var dialog = Cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Editar Producto", Cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Escape_ClosesDialog()
    {
        var closed = false;
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        Cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.True(closed);
    }

    [Fact]
    public void BackdropClick_ClosesDialog()
    {
        var closed = false;
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => closed = true)));

        Cut.Find("[data-testid='product-form-backdrop']").Click();

        Assert.True(closed);
    }

    [Fact]
    public void EditMode_RendersStockInput_PrefilledWithCurrentStock()
    {
        var product = MakeProduct(stock: 85m);
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        var stockInput = Cut.Find("#pfm-stock");
        Assert.Equal("85", stockInput.GetAttribute("value"));
    }

    [Fact]
    public void AddMode_DoesNotRenderStockInput()
    {
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Assert.Throws<ElementNotFoundException>(() => Cut.Find("#pfm-stock"));
    }

    [Fact]
    public async Task EditMode_SaveWithChangedStock_UpdatesInventoryPreservingMinStock()
    {
        var product = MakeProduct(stock: 85m);
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Cut.Find("#pfm-stock").Input("90");
        Submit();

        _productService.Verify(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        _inventoryService.Verify(s => s.UpdateInventoryAsync(
            Guid.Parse(StoreId),
            product.Id,
            It.Is<UpdateInventoryDto>(d => d.Stock == 90m && d.MinStock == 5),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EditMode_SaveWithUnchangedStock_DoesNotCallInventory()
    {
        var product = MakeProduct(stock: 85m);
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Submit();

        _inventoryService.Verify(s => s.UpdateInventoryAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void EditMode_RendersDeleteButton_AndFiresOnDelete()
    {
        var deleted = false;
        var product = MakeProduct();
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId))
            .Add(c => c.OnDelete, EventCallback.Factory.Create(this, () => deleted = true)));

        var deleteButton = Cut.FindAll("button").First(b => b.TextContent.Contains("Eliminar Producto"));
        deleteButton.Click();

        Assert.True(deleted);
    }

    [Fact]
    public void AddMode_DoesNotRenderDeleteButton()
    {
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Assert.DoesNotContain(Cut.FindAll("button"), b => b.TextContent.Contains("Eliminar Producto"));
    }

    [Fact]
    public void DescriptionField_OpensSubModal_AndGuardarAppliesToForm()
    {
        var product = MakeProduct();
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        // Compact field, not a plain textarea, before opening the sub-modal
        Assert.Throws<ElementNotFoundException>(() => Cut.Find("#pfm-description textarea"));

        Cut.Find("#pfm-description").Click();
        var textarea = Cut.Find("textarea");
        Assert.Equal(string.Empty, textarea.TextContent);

        textarea.Change("Nueva descripción");
        Cut.FindAll("button").First(b => b.TextContent.Trim() == "Guardar").Click();

        Assert.Contains("Nueva descripción", Cut.Find("#pfm-description").TextContent);
    }
}
