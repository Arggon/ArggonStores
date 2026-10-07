using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-decimal-culture-bind-trap-money-inputs on the product form:
/// the price, tax-rate and stock inputs are HTML number inputs whose DOM value is always
/// canonical ("." decimal separator, no thousands separators) whatever the browser locale.
/// Committing "10.5" must create/update with 10.5 (never 105), ambiguous text must be
/// rejected visibly, and the rendered value attributes must be invariant.
/// The tax field collects a percentage (21 = 21%) and converts it to the stored
/// fraction on submit (bug-product-form-tax-rate-percent-trap).
/// </summary>
/// <remarks>
/// Mutates the process-global culture, so it joins the non-parallel
/// <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class ProductFormModalCultureTest : BunitContext
{
    private const string StoreId = "11111111-1111-1111-1111-111111111111";

    private readonly Mock<IProductService> _productService = new();
    private readonly Mock<ICategoryService> _categoryService = new();
    private readonly Mock<IStoreProductClientService> _storeProductService = new();
    private readonly Mock<IStoreInventoryClientService> _inventoryService = new();
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService = new();
    private readonly Guid _categoryId = Guid.NewGuid();

    public ProductFormModalCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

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

    private IRenderedComponent<ProductFormModal> RenderAddForm()
        => Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Add));

    private static void Submit(IRenderedComponent<ProductFormModal> cut) => cut.Find("form").Submit();

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void PriceAndTaxInputs_DotDecimals_CreateWithTypedValues(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            CreateProductRequest? captured = null;
            _productService
                .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
                .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
                .ReturnsAsync(new ProductDetailDto());

            var cut = RenderAddForm();
            cut.Find("#pfm-name").Input("Manzanas");
            cut.Find("#pfm-category").Change(_categoryId.ToString());
            cut.Find("#pfm-price").Input("10.5");
            // The tax input is a percentage: "10.5" means 10.5%, stored as 0.105.
            // The persistence column is decimal(18,4) since
            // bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs, so the
            // fraction survives storage exactly (decimal(18,2) used to round it to 0.11).
            cut.Find("#pfm-tax-rate").Input("10.5");
            Submit(cut);

            Assert.NotNull(captured);
            Assert.Equal(10.5m, captured!.Price);
            Assert.Equal(0.105m, captured.TaxRate);
        });
    }

    [Fact]
    public void TaxPercent_SubPercentEntry_CreatesWithExactFraction()
    {
        // product-tax-rate-input-141 "Sub-percent entry persists exactly": "0.5" means
        // 0.5% and converts to the fraction 0.005; the stored scale (decimal(18,4))
        // carries it without rounding
        // (bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs).
        CreateProductRequest? captured = null;
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .Callback<CreateProductRequest, CancellationToken>((request, _) => captured = request)
            .ReturnsAsync(new ProductDetailDto());

        var cut = RenderAddForm();
        cut.Find("#pfm-name").Input("Manzanas");
        cut.Find("#pfm-category").Change(_categoryId.ToString());
        cut.Find("#pfm-price").Input("5");
        cut.Find("#pfm-tax-rate").Input("0.5");
        Submit(cut);

        Assert.NotNull(captured);
        Assert.Equal(0.005m, captured!.TaxRate);
    }

    [Fact]
    public void TaxPercent_FinerThanSupportedPrecision_IsRejectedVisibly()
    {
        // product-tax-rate-input-141 "Finer-than-supported entry is rejected visibly":
        // "0.005" (three percent fraction digits) cannot survive the stored fraction
        // scale, so the form rejects it inline instead of letting the column round it
        // silently (bug-tax-rate-column-precision-silently-rounds-sub-percent-inputs).
        var cut = RenderAddForm();
        cut.Find("#pfm-name").Input("Manzanas");
        cut.Find("#pfm-category").Change(_categoryId.ToString());
        cut.Find("#pfm-price").Input("5");
        cut.Find("#pfm-tax-rate").Input("0.005");
        Submit(cut);

        _productService.Verify(
            s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
        var error = cut.Find("[data-testid='pfm-tax-rate-error']");
        Assert.Contains("2 decimales", error.TextContent);
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void TaxPercent_OutOfRange_IsRejectedVisibly(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var cut = RenderAddForm();
            cut.Find("#pfm-name").Input("Manzanas");
            cut.Find("#pfm-category").Change(_categoryId.ToString());
            cut.Find("#pfm-price").Input("5");
            // Chromium deletes a comma typed into a number input, so a cashier's
            // "10,5" reaches the DOM as "105" (105%): the percent bound rejects it
            // instead of persisting a 1.05 fraction.
            cut.Find("#pfm-tax-rate").Input("105");
            Submit(cut);

            _productService.Verify(
                s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);
            Assert.NotNull(cut.Find("[data-testid='pfm-tax-rate-error']"));
        });
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void WeightStockInput_DotDecimal_RendersCanonicalTextAndUpdatesWithTypedValue(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var product = CatalogTestFixtures.MakeProduct(name: "Manzanas", price: 5m, stock: 2.5m, unitType: "Weight");
            _productService
                .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ProductDetailDto { Id = product.Id });

            var cut = Render<ProductFormModal>(p => p
                .Add(c => c.IsOpen, true)
                .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
                .Add(c => c.EditingProduct, product)
                .Add(c => c.StoreId, Guid.Parse(StoreId)));

            Assert.Equal("2.5", cut.Find("#pfm-stock").GetAttribute("value"));

            cut.Find("#pfm-stock").Input("1.25");
            Submit(cut);

            _inventoryService.Verify(s => s.UpdateInventoryAsync(
                Guid.Parse(StoreId),
                product.Id,
                It.Is<UpdateInventoryDto>(d => d.Stock == 1.25m),
                It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Fact]
    public void PriceInput_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderAddForm();
            cut.Find("#pfm-name").Input("Manzanas");
            cut.Find("#pfm-category").Change(_categoryId.ToString());

            // "1,5" is not a canonical number-input value; an invariant parse with
            // NumberStyles.Number would read it as 15 and create the product at 15.
            cut.Find("#pfm-price").Input("1,5");
            Submit(cut);

            _productService.Verify(
                s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);
            Assert.Contains("precio válido", cut.Markup);
        });
    }

    [Fact]
    public void StockInput_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        var product = CatalogTestFixtures.MakeProduct(name: "Manzanas", price: 5m, stock: 85m);
        _productService
            .Setup(s => s.UpdateProductAsync(product.Id, It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        var cut = Render<ProductFormModal>(p => p
            .Add(c => c.IsOpen, true)
            .Add(c => c.Mode, ProductFormModal.FormMode.Edit)
            .Add(c => c.EditingProduct, product)
            .Add(c => c.StoreId, Guid.Parse(StoreId)));

        cut.Find("#pfm-stock").Input("1,5");
        Submit(cut);

        _inventoryService.Verify(
            s => s.UpdateInventoryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Contains("stock válido", cut.Markup);
    }
}
