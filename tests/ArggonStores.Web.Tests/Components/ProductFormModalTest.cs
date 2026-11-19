using ArggonStores.Shared.Products;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Forms;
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

    private readonly Guid _categoryId = Guid.NewGuid();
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
                new List<CategoryListDto> { new() { Id = _categoryId, Name = "Frutas" } },
                false, false, null, false));
        _keyboardShortcutService
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>?>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton(_storeProductService.Object);
        Services.AddSingleton(_inventoryService.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_keyboardShortcutService.Object);
    }

    // Legacy local pinned name/price/stock and a fresh CategoryId per call — the
    // named args keep the built ProductDto byte-identical (task-issue-36).
    private ProductDto MakeProduct(
        decimal stock = 85m,
        string unitType = "Unit",
        decimal? taxRate = null,
        IReadOnlyList<ProductImageDto>? images = null)
    {
        var product = CatalogTestFixtures.MakeProduct(
            name: "Manzanas", price: 5m, stock: stock, unitType: unitType, taxRate: taxRate, categoryId: Guid.NewGuid());
        return product with { Images = images ?? [] };
    }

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
        Assert.Equal("Editar producto", Cut.Find($"#{labelledBy}").TextContent.Trim());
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

    // #854: the form runs the shared ProductValidator, so an overlong barcode is
    // shown on the field and never sent to the API.
    [Fact]
    public void EditMode_OverlongBarcode_ShowsError_AndDoesNotSave()
    {
        var product = MakeProduct();
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Cut.Find("#pfm-barcode").Change(new string('1', 51));
        Submit();

        Assert.Equal("El código de barras puede tener hasta 50 caracteres. Revisá que esté bien copiado.", Cut.Find("#pfm-barcode-error").TextContent);
        _productService.Verify(s => s.UpdateProductAsync(It.IsAny<Guid>(), It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void RenderEdit() =>
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, MakeProduct())
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

    // #854 P3-3: no maxlength on the barcode, so a long paste is flagged, not silently cut.
    [Fact]
    public void Barcode_HasNoMaxLength_SoPastesAreNotTruncated()
    {
        RenderEdit();
        Assert.False(Cut.Find("#pfm-barcode").HasAttribute("maxlength"));
    }

    // #854 P2-1: the error is tied to the field (aria-invalid, aria-describedby, red border).
    [Fact]
    public void OverlongBarcode_MarksTheFieldInvalid()
    {
        RenderEdit();
        Cut.Find("#pfm-barcode").Change(new string('1', 51));
        Submit();

        var input = Cut.Find("#pfm-barcode");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal("pfm-barcode-error", input.GetAttribute("aria-describedby"));
        Assert.Contains("border-error", input.ClassName);
    }

    [Fact]
    public void ValidBarcode_IsNotMarkedInvalid()
    {
        RenderEdit();
        var input = Cut.Find("#pfm-barcode");
        Assert.False(input.HasAttribute("aria-invalid"));
        Assert.False(input.HasAttribute("aria-describedby"));
    }

    [Fact]
    public void OverlongDescription_ShowsError_OnTheDescriptionButton_AndDoesNotSave()
    {
        RenderEdit();
        Cut.Find("#pfm-description").Click();
        Cut.Find("[data-testid='inventory-description-modal-input']").Input(new string('d', 1001));
        Cut.Find("[data-testid='inventory-description-modal-save']").Click();
        Submit();

        Assert.Equal("La descripción puede tener hasta 1000 caracteres. Acortala.", Cut.Find("#pfm-description-error").TextContent);
        var button = Cut.Find("#pfm-description");
        Assert.Equal("true", button.GetAttribute("aria-invalid"));
        Assert.Equal("pfm-description-error", button.GetAttribute("aria-describedby"));
        Assert.Contains("border-error", button.ClassName);
        _productService.Verify(s => s.UpdateProductAsync(It.IsAny<Guid>(), It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void UndefinedUnitType_ShowsError_OnTheSelect_AndDoesNotSave()
    {
        RenderEdit();
        Cut.Find("#pfm-unit-type").Change("Box");
        Submit();

        Assert.Equal("Elegí Unidad o Peso.", Cut.Find("#pfm-unit-type-error").TextContent);
        var select = Cut.Find("#pfm-unit-type");
        Assert.Equal("true", select.GetAttribute("aria-invalid"));
        Assert.Equal("pfm-unit-type-error", select.GetAttribute("aria-describedby"));
        Assert.Contains("border-error", select.ClassName);
        _productService.Verify(s => s.UpdateProductAsync(It.IsAny<Guid>(), It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()), Times.Never);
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

        var deleteButton = Cut.FindAll("button").First(b => b.TextContent.Contains("Eliminar producto"));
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

        Assert.DoesNotContain(Cut.FindAll("button"), b => b.TextContent.Contains("Eliminar producto"));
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

        textarea.Input("Nueva descripción");
        Cut.FindAll("button").First(b => b.TextContent.Trim() == "Guardar").Click();

        Assert.Contains("Nueva descripción", Cut.Find("#pfm-description").TextContent);
    }

    // ── Tax rate unit (bug-product-form-tax-rate-percent-trap) ────────────────
    // The input collects a percentage (21 = 21%); the API stores/returns the
    // fraction (0.21). Stored values outside [0,1] are legacy data and must be
    // surfaced and correctable, never silently written back.

    [Fact]
    public void EditMode_RendersTaxInputAsPercentOfStoredFraction()
    {
        var product = MakeProduct(taxRate: 0.21m);
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Assert.Equal("21", Cut.Find("#pfm-tax-rate").GetAttribute("value"));

        // product-tax-rate-input-141 "Form renders the stored fraction as a
        // percentage": the label declares the percent unit, so the manager reads
        // the input as 21 (percent), never as the stored fraction.
        Assert.Contains("(%)", Cut.Find("label[for='pfm-tax-rate']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AddMode_DefaultsTaxInputToZeroPercent()
    {
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Assert.Equal("0", Cut.Find("#pfm-tax-rate").GetAttribute("value"));
    }

    [Fact]
    public void AddMode_TaxPercent_SubmitsStoredFraction()
    {
        CreateProductRequest? captured = null;
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto());

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        Cut.Find("#pfm-tax-rate").Input("21");
        Submit();

        Assert.NotNull(captured);
        Assert.Equal(0.21m, captured!.TaxRate);
    }

    // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled off the
    // tax-rate field hides, a create sends rate 0, and an edit keeps the loaded
    // rate untouched.
    [Fact]
    public void TaxesDisabled_AddMode_HidesTaxRateField()
    {
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags(taxesEnabled: false));

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Assert.Empty(Cut.FindAll("#pfm-tax-rate"));
    }

    [Fact]
    public void TaxesDisabled_AddMode_SubmitsZeroTaxRate()
    {
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags(taxesEnabled: false));

        CreateProductRequest? captured = null;
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto());

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        Submit();

        Assert.NotNull(captured);
        Assert.Equal(0m, captured!.TaxRate);
    }

    [Fact]
    public void TaxesDisabled_EditMode_KeepsLoadedTaxRateUntouched()
    {
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags(taxesEnabled: false));

        var product = MakeProduct(taxRate: 0.21m);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product));

        Assert.Empty(Cut.FindAll("#pfm-tax-rate"));

        Cut.Find("#pfm-name").Input("Manzanas editing");
        Submit();

        _productService.Verify(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(captured);
        Assert.Equal(0.21m, captured!.TaxRate);
    }

    [Fact]
    public void TaxesDisabled_EditMode_LegacyOutOfRangeRate_SavesUnchanged()
    {
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags(taxesEnabled: false));

        // A legacy out-of-range rate blocked every save while the field was
        // visible (bug-product-form-tax-rate-percent-trap); with the field hidden
        // the save must go through and the stored rate stays byte-identical.
        var product = MakeProduct(taxRate: 1.5m);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product));

        Cut.Find("#pfm-name").Input("Manzanas legacy");
        Submit();

        Assert.NotNull(captured);
        Assert.Equal(1.5m, captured!.TaxRate);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("100", 1)]
    public void AddMode_TaxPercentBoundaries_SubmitTheBoundFractions(string enteredPercent, decimal expectedFraction)
    {
        // product-tax-rate-input-141 "Boundary percentages are accepted": the input
        // accepts 0% and 100% (inclusive) and converts them to the stored fractions
        // 0 and 1 — both bounds submit, neither is rejected.
        CreateProductRequest? captured = null;
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto());

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        Cut.Find("#pfm-tax-rate").Input(enteredPercent);
        Submit();

        _productService.Verify(
            s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.NotNull(captured);
        Assert.Equal(expectedFraction, captured!.TaxRate);
        Assert.Empty(Cut.FindAll("[data-testid='pfm-tax-rate-error']"));
    }

    [Fact]
    public void TaxPercent_NonCanonicalCommaText_IsRejectedVisibly()
    {
        // product-tax-rate-input-141 "Non-numeric text is rejected visibly": "1,5" is
        // not a canonical number-input value — an invariant NumberStyles.Number parse
        // would read it as 15 (15%), so the committed text is rejected inline and the
        // API is never called (same grammar the price/stock fields pin).
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        Cut.Find("#pfm-tax-rate").Input("1,5");
        Submit();

        _productService.Verify(
            s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
        var error = Cut.Find("[data-testid='pfm-tax-rate-error']");
        Assert.Contains("tasa", error.TextContent, StringComparison.OrdinalIgnoreCase);
        // Form field rejections follow the unified contract (spec
        // invalid-input-feedback-144): the message is announced (role="alert") and
        // the rejected field is flagged aria-invalid and linked to its message via
        // aria-describedby.
        Assert.Equal("alert", error.GetAttribute("role"));
        var input = Cut.Find("#pfm-tax-rate");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
    }

    [Fact]
    public void AddMode_TaxPercentAboveRange_IsRejectedVisibly()
    {
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        Cut.Find("#pfm-tax-rate").Input("101");
        Submit();

        _productService.Verify(
            s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.NotNull(Cut.Find("[data-testid='pfm-tax-rate-error']"));
    }

    [Fact]
    public void EditMode_StoredRateOutOfRange_ShowsWarningAndBlocksSaveUntilCorrected()
    {
        var product = MakeProduct(taxRate: 10m);
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        // Stored fraction 10 renders as 1000% and is flagged before any submit.
        Assert.Equal("1000", Cut.Find("#pfm-tax-rate").GetAttribute("value"));
        Assert.NotNull(Cut.Find("[data-testid='pfm-tax-rate-warning']"));

        Submit();

        _productService.Verify(
            s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.NotNull(Cut.Find("[data-testid='pfm-tax-rate-error']"));

        Cut.Find("#pfm-tax-rate").Input("21");
        Submit();

        _productService.Verify(
            s => s.UpdateProductAsync(product.Id, It.Is<UpdateProductRequest>(r => r.TaxRate == 0.21m), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── Category refresh on open (bug-inventory-new-category-missing-from-product-form) ──
    // The modal stays mounted while its page lives on, so the OnInitializedAsync
    // category load goes stale the moment a category is created in Gestionar
    // Categorias. Each closed→open transition must re-fetch the list so the
    // select offers the new category without a full page reload.

    [Fact]
    public void OpenAfterCategoryCreated_ShowsNewCategoryWithoutFullReload()
    {
        var categories = new List<CategoryListDto> { new() { Id = _categoryId, Name = "Frutas" } };
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => QueryResultFixtures.Success(new List<CategoryListDto>(categories)));

        // Mounted closed with the page, exactly as Inventory hosts it.
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, false)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        // A category is created in Gestionar Categorias; the page refreshes only
        // its own lists while this instance stays mounted with its stale list.
        var created = new CategoryListDto { Id = Guid.NewGuid(), Name = "QA-mgr-cat-nueva" };
        categories.Add(created);

        // The page opens the product form — no component recreation, no reload.
        Cut.Render(p => p.Add(c => c.IsOpen, true));

        Cut.WaitForAssertion(() => Assert.Contains(
            Cut.FindAll("#pfm-category option"),
            o => o.TextContent.Trim() == created.Name));
        // The open transition re-fetched, so the option came from the server.
        _categoryService.Verify(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));

        // Closing and reopening after another creation stays fresh too.
        Cut.Render(p => p.Add(c => c.IsOpen, false));
        var second = new CategoryListDto { Id = Guid.NewGuid(), Name = "QA-mgr-cat-segunda" };
        categories.Add(second);
        Cut.Render(p => p.Add(c => c.IsOpen, true));

        Cut.WaitForAssertion(() => Assert.Contains(
            Cut.FindAll("#pfm-category option"),
            o => o.TextContent.Trim() == second.Name));
        _categoryService.Verify(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));

        // While the form stays open, a parent re-render must not re-fetch again.
        Cut.Render(p => p.Add(c => c.StoreId, Guid.Parse(StoreId)));
        _categoryService.Verify(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public void BarcodePlaceholder_IsSpanish()
    {
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, MakeProduct())
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        Assert.Equal("Ej.: 7891234567890", Cut.Find("#pfm-barcode").GetAttribute("placeholder"));
    }

    // ── Images section (spec-product-images-147) ──────────────────────────────
    // The form lists the product's current images (first = primary), lets the seller
    // remove and reorder them, add local files validated with the shared
    // ProductImageRules, and submits the ordered set on create and update.

    private static InputFileContent PngFile(string name = "foto.png") =>
        InputFileContent.CreateFromBinary(ProductImageTestFixtures.PngBytes(), name, null, "image/png");

    private void UploadFiles(params InputFileContent[] files) =>
        Cut!.FindComponent<InputFile>().UploadFiles(files);

    private void RenderEdit(ProductDto product) =>
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product));

    [Fact]
    public void EditMode_WithExistingImages_ListsThem_FirstMarkedPrimary()
    {
        var images = ProductImageTestFixtures.MakeImages(3);

        RenderEdit(MakeProduct(images: images));

        Assert.Equal(3, Cut!.FindAll("[data-testid='pfm-images-list'] li").Count);
        Assert.NotNull(Cut.Find("[data-testid='pfm-image-primary-badge']"));
        Assert.Equal(images[0].Url, Cut.Find("[data-testid='pfm-image-0'] img").GetAttribute("src"));
        // Every non-primary image offers "Hacer principal"; all of them offer removal.
        Assert.Equal(2, Cut.FindAll("button[data-testid^='pfm-image-make-primary-']").Count);
        Assert.Equal(3, Cut.FindAll("button[data-testid^='pfm-image-remove-']").Count);
    }

    [Fact]
    public void AddMode_WithoutImages_ShowsEmptyStateAndUploadControl()
    {
        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Assert.NotNull(Cut.Find("[data-testid='pfm-images-empty']"));
        Assert.NotNull(Cut.Find("[data-testid='pfm-images-input']"));
        Assert.Empty(Cut.FindAll("[data-testid='pfm-images-list']"));
    }

    [Fact]
    public void RemoveImage_DropsItFromTheSubmittedOrderedSet()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var product = MakeProduct(images: images);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });
        RenderEdit(product);

        Cut!.Find("[data-testid='pfm-image-remove-1']").Click();
        Submit();

        Assert.NotNull(captured);
        Assert.Equal(2, captured!.Images!.Count);
        Assert.Equal(images[0].Id, captured.Images[0].Id);
        Assert.Equal(images[2].Id, captured.Images[1].Id);
    }

    [Fact]
    public void MakePrimary_MovesTheMarkedImageToTheFrontOfTheSubmittedSet()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var product = MakeProduct(images: images);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });
        RenderEdit(product);

        Cut!.Find("[data-testid='pfm-image-make-primary-2']").Click();
        Submit();

        Assert.NotNull(captured);
        Assert.Equal(images[2].Id, captured!.Images![0].Id);
        Assert.Equal(images[0].Id, captured.Images[1].Id);
        Assert.Equal(images[1].Id, captured.Images[2].Id);
    }

    [Fact]
    public void LocalUpload_ShowsPreview_AndSubmitsContentTypeAndBase64()
    {
        var images = ProductImageTestFixtures.MakeImages(1);
        var product = MakeProduct(images: images);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });
        RenderEdit(product);

        UploadFiles(PngFile());
        Cut!.WaitForAssertion(() => Assert.Equal(2, Cut.FindAll("[data-testid='pfm-images-list'] li").Count));

        // The locally selected file is previewed through its data URL.
        var preview = Cut.Find("[data-testid='pfm-image-1'] img").GetAttribute("src");
        Assert.StartsWith("data:image/png;base64,", preview, StringComparison.Ordinal);

        Submit();

        Assert.NotNull(captured);
        Assert.Equal(2, captured!.Images!.Count);
        Assert.Equal(images[0].Id, captured.Images[0].Id);
        Assert.Null(captured.Images[1].Id);
        Assert.Equal(ProductImageRules.PngContentType, captured.Images[1].ContentType);
        Assert.Equal(Convert.ToBase64String(ProductImageTestFixtures.PngBytes()), captured.Images[1].DataBase64);
    }

    [Fact]
    public void LocalUpload_InvalidRaster_ShowsVisibleError_AndIsNotSubmitted()
    {
        var product = MakeProduct();
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });
        RenderEdit(product);

        UploadFiles(InputFileContent.CreateFromBinary(
            ProductImageTestFixtures.InvalidImageBytes(), "logo.svg", null, "image/svg+xml"));
        Cut!.WaitForAssertion(() => Assert.NotNull(Cut.Find("[data-testid='pfm-images-error']")));

        Assert.Contains("no es una imagen JPG, PNG o WebP válida", Cut.Find("[data-testid='pfm-images-error']").TextContent);
        Assert.Empty(Cut.FindAll("[data-testid='pfm-images-list']"));

        Submit();

        Assert.NotNull(captured);
        // The rejected file never reaches the request; update sends the explicit
        // (empty) set, which matches the product's current state.
        Assert.NotNull(captured!.Images);
        Assert.Empty(captured.Images!);
    }

    [Fact]
    public void LocalUpload_OversizedImage_ShowsVisibleError_AndIsNotAdded()
    {
        RenderEdit(MakeProduct());

        UploadFiles(InputFileContent.CreateFromBinary(
            ProductImageTestFixtures.PngBytes(ProductImageRules.MaxImageBytes + 1), "grande.png", null, "image/png"));
        Cut!.WaitForAssertion(() => Assert.NotNull(Cut.Find("[data-testid='pfm-images-error']")));

        Assert.Contains("supera el máximo de 2 MB", Cut.Find("[data-testid='pfm-images-error']").TextContent);
        Assert.Empty(Cut.FindAll("[data-testid='pfm-images-list']"));
    }

    [Fact]
    public void ExistingEightImages_PreventAddingMore_AndSubmitAllEight()
    {
        var images = ProductImageTestFixtures.MakeImages(ProductImageRules.MaxImagesPerProduct);
        var product = MakeProduct(images: images);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });
        RenderEdit(product);

        Assert.Equal(ProductImageRules.MaxImagesPerProduct, Cut!.FindAll("[data-testid='pfm-images-list'] li").Count);
        // At the cap the upload control is replaced by the explanatory message.
        Assert.Empty(Cut.FindAll("[data-testid='pfm-images-input']"));
        Assert.NotNull(Cut.Find("[data-testid='pfm-images-max']"));

        Submit();

        Assert.NotNull(captured);
        Assert.Equal(ProductImageRules.MaxImagesPerProduct, captured!.Images!.Count);
        Assert.All(captured.Images!, image => Assert.NotNull(image.Id));
    }

    [Fact]
    public void UploadSelectionBeyondRemainingCapacity_IsRefused_WithMessage()
    {
        // Seven kept images + two selected files: the eighth is added, the ninth is
        // refused with the explanatory message and never submitted.
        var images = ProductImageTestFixtures.MakeImages(ProductImageRules.MaxImagesPerProduct - 1);
        var product = MakeProduct(images: images);
        UpdateProductRequest? captured = null;
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, UpdateProductRequest, CancellationToken>((_, request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });
        RenderEdit(product);

        UploadFiles(PngFile("uno.png"), PngFile("dos.png"));
        Cut!.WaitForAssertion(() => Assert.Equal(
            ProductImageRules.MaxImagesPerProduct, Cut.FindAll("[data-testid='pfm-images-list'] li").Count));

        Assert.Contains(
            $"Máximo {ProductImageRules.MaxImagesPerProduct} imágenes",
            Cut.Find("[data-testid='pfm-images-error']").TextContent);

        Submit();

        Assert.NotNull(captured);
        Assert.Equal(ProductImageRules.MaxImagesPerProduct, captured!.Images!.Count);
    }

    [Fact]
    public void CreateWithoutImages_SendsNoImages()
    {
        CreateProductRequest? captured = null;
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto());

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        Submit();

        Assert.NotNull(captured);
        Assert.Null(captured!.Images);
    }

    [Fact]
    public void CreateWithImages_SendsTheOrderedSelection()
    {
        CreateProductRequest? captured = null;
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto());

        Cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

        Cut.Find("#pfm-name").Input("Manzanas");
        Cut.Find("#pfm-category").Change(_categoryId.ToString());
        Cut.Find("#pfm-price").Input("5");
        UploadFiles(PngFile("uno.png"), PngFile("dos.png"));
        Cut.WaitForAssertion(() => Assert.Equal(2, Cut.FindAll("[data-testid='pfm-images-list'] li").Count));
        Submit();

        Assert.NotNull(captured);
        Assert.Equal(2, captured!.Images!.Count);
        Assert.All(captured.Images!, image =>
        {
            Assert.Null(image.Id);
            Assert.Equal(ProductImageRules.PngContentType, image.ContentType);
            Assert.False(string.IsNullOrEmpty(image.DataBase64));
        });
    }
}
