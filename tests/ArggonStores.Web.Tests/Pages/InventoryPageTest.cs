using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Pages;

public class InventoryPageTest : BunitContext
{
    private readonly Guid _storeId = Guid.NewGuid();
    private readonly Guid _categoryId = Guid.NewGuid();

    private readonly Mock<IStoreInventoryClientService> _inventoryService;
    private readonly Mock<IStoreProductClientService> _productClientService;
    private readonly Mock<IStorePricingClientService> _pricingService;
    private readonly Mock<IAuthState> _authState;
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;
    private readonly Mock<IBarcodeScanService> _barcodeScanService;
    private readonly Mock<IKeyboardShortcutService> _keyboardShortcutService;
    private readonly Mock<IStoreAccessState> _storeAccess;

    public InventoryPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        // Inventory (task-replace-remaining-systemtimerstimer-debounces) resolves
        // the search-debounce clock from DI; every render of the page needs it.
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(TimeProvider.System);

        _inventoryService = new Mock<IStoreInventoryClientService>();
        _productClientService = new Mock<IStoreProductClientService>();
        _pricingService = new Mock<IStorePricingClientService>();
        _authState = new Mock<IAuthState>();
        _productService = new Mock<IProductService>();
        _categoryService = new Mock<ICategoryService>();
        _barcodeScanService = new Mock<IBarcodeScanService>();
        _keyboardShortcutService = new Mock<IKeyboardShortcutService>();

        // 973 S2b: the page gates catalog mutate controls on the access state.
        // Active/full capabilities by default; the S2b tests flip
        // CanMutateCatalog to false to model ReadOnly / BillingOnly / Suspended.
        _storeAccess = new Mock<IStoreAccessState>();
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);

        _keyboardShortcutService
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>?>()))
            .ReturnsAsync(new Mock<IAsyncDisposable>().Object);

        _authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());

        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<CategoryListDto>>(
                new List<CategoryListDto> { new() { Id = _categoryId, Name = "Frutas" } },
                isLoading: false, isError: false, error: null, isStale: false));

        _inventoryService
            .Setup(s => s.GetStoreInventoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<InventoryDto>>(new List<InventoryDto>(), false, false, null, false));

        Services.AddSingleton(_inventoryService.Object);
        Services.AddSingleton(_productClientService.Object);
        Services.AddSingleton(_pricingService.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton(_barcodeScanService.Object);
        Services.AddSingleton(_keyboardShortcutService.Object);
        Services.AddSingleton(_storeAccess.Object);
    }

    // Adapter: the shared fixture covers construction; this test's locals pin
    // CategoryId to the instance field and IsActive = true (task-issue-36).
    private ProductDto MakeProduct(Guid? id = null, string name = "Test Product", decimal price = 10m, decimal stock = 50, string? barcode = "123456", decimal? taxRate = null)
        => CatalogTestFixtures.MakeProduct(id, name, price, stock, barcode: barcode, isActive: true, categoryId: _categoryId, taxRate: taxRate);

    private void SetupProducts(params ProductDto[] products)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = products.Length,
                    PageSize = 20,
                },
                isLoading: false, isError: false, error: null, isStale: false));
    }

    private void SetupSearchableProducts(ProductDto[] initialPage, params ProductDto[] catalog)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int page, int pageSize, string? search, string? categoryId, CancellationToken ct) =>
            {
                var items = string.IsNullOrWhiteSpace(search)
                    ? initialPage.ToList()
                    : catalog.Where(p =>
                        (!string.IsNullOrEmpty(p.Barcode) && p.Barcode.Contains(search, StringComparison.OrdinalIgnoreCase))
                        || p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();

                return new QueryResult<PaginatedResponse<ProductDto>>(
                    new PaginatedResponse<ProductDto>
                    {
                        Items = items.AsReadOnly(),
                        TotalCount = items.Count,
                        PageSize = pageSize,
                    },
                    isLoading: false, isError: false, error: null, isStale: false);
            });
    }

    // OpenSpec add-shared-pagernav-component, task 3.2: multi-page data for the
    // PagerNav assertions. PaginatedResponse.TotalPages is computed from
    // TotalCount / PageSize, so `totalPages * 20` products "exist" server-side
    // while the page only receives its own slice — mirroring the storefront's
    // SetupPagedProducts pattern (StorefrontPaginationTest) at Inventory's
    // PageSize of 20.
    private void SetupPagedProducts(int totalPages, params ProductDto[] items)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    TotalCount = totalPages * 20,
                    PageSize = 20,
                },
                isLoading: false, isError: false, error: null, isStale: false));
    }

    private void SetupPagedProductsForPage(int page, int totalPages, params ProductDto[] items)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    TotalCount = totalPages * 20,
                    PageSize = 20,
                },
                isLoading: false, isError: false, error: null, isStale: false));
    }

    private void NavigateTo(string uri)
    {
        var navigationManager = Services.GetRequiredService<NavigationManager>();
        navigationManager.NavigateTo(uri);
    }

    private void OpenStockModalForFirstProduct(IRenderedComponent<Inventory> cut)
    {
        cut.FindAll("tbody tr")[0].Children[3].Click();
    }

    [Fact]
    public void Renders_ProductsFromMockedService()
    {
        SetupProducts(MakeProduct(name: "Manzanas", price: 2.5m, stock: 8), MakeProduct(name: "Plátanos", price: 1.2m, stock: 30));

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Plátanos", cut.Markup);
        Assert.Contains("$2,50", cut.Markup);
        Assert.Contains(">Editar</th>", cut.Markup);
        Assert.DoesNotContain(">Edit</th>", cut.Markup);
        Assert.Equal(2, cut.FindAll("tbody tr").Count);
        Assert.Contains("Total de productos", cut.Markup);
    }


    // ---- 973 S2b: catalog mutate controls follow the access capabilities ----

    [Fact]
    public void T_ui_s2b_ReadOnly_HidesProductCreateAndEditAffordances()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        SetupProducts(MakeProduct(name: "Manzanas", price: 2.5m, stock: 8));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Mutate entry points are gone...
        Assert.DoesNotContain("Agregar producto", cut.Markup);
        Assert.DoesNotContain("Gestionar categorías", cut.Markup);
        Assert.DoesNotContain(">Editar</th>", cut.Markup);
        Assert.Empty(cut.FindAll("button[title=\"Editar producto\"]"));
        Assert.Empty(cut.FindAll("tbody td[tabindex=\"0\"]"));

        // ...while the read view keeps the values visible and the copy stops
        // telling the manager to edit (S2b follow-up).
        Assert.Contains("$2,50", cut.Markup);
        Assert.Contains("data-testid=\"inventory-price-readonly\"", cut.Markup);
        Assert.Contains("data-testid=\"inventory-stock-readonly\"", cut.Markup);
        Assert.Contains("Tus productos y stock", cut.Markup);
        Assert.DoesNotContain("Administrá tus productos y stock", cut.Markup);
    }

    [Fact]
    public void T_ui_s2b_ReadOnly_PriceAndStockCellsHaveNoEditors()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        SetupProducts(MakeProduct(name: "Manzanas", price: 2.5m, stock: 8));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var cells = cut.FindAll("tbody tr")[0].Children;

        // The values stay readable...
        Assert.Contains("$2,50", cells[2].TextContent);
        Assert.Contains("8", cells[3].TextContent);

        // ...but bUnit's strict dispatcher proves neither cell carries a click
        // handler anymore (a click with no handler throws), so no editor can open.
        Assert.Throws<MissingEventHandlerException>(() => cells[2].Click());
        Assert.Throws<MissingEventHandlerException>(() => cells[3].Click());
        Assert.DoesNotContain("Editar precio:", cut.Markup);
        Assert.DoesNotContain("Editar stock:", cut.Markup);
    }

    [Fact]
    public void T_ui_s2b_CanMutateCatalog_ShowsProductCreateAndEditAffordances()
    {
        SetupProducts(MakeProduct(name: "Manzanas", price: 2.5m, stock: 8));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Agregar producto", cut.Markup);
        Assert.Contains("Gestionar categorías", cut.Markup);
        Assert.Contains(">Editar</th>", cut.Markup);
        Assert.Single(cut.FindAll("button[title=\"Editar producto\"]"));
        Assert.Single(cut.FindAll("tbody td[tabindex=\"0\"]"), td => td.TextContent.Contains("$2,50"));
    }

    // ---- Summary-card hover affordance (bug-manager-kpi-cards-pop-on-hover-inventario-pedidos-ventas)
    // The "Total de productos" summary card is display-only, so it renders the
    // plain Card class set (shadow-card + transition) — never the opt-in hover
    // pop (lift + spring shadow) that signals interactivity. Each card is
    // pinned by its own deterministic selector: the summary card by its
    // flex-1 sizing Class, the search card below it by its p-4 spacing Class.

    [Fact]
    public void SummaryCard_RendersWithoutHoverPopAffordance()
    {
        SetupProducts(MakeProduct(name: "Manzanas"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // The summary Card root is the page's only div carrying both the
        // non-hover shadow and the flex-1 sizing Class.
        var summaryCard = cut.Find("div.flex-1.shadow-card");
        Assert.Contains("transition-all duration-200", summaryCard.ClassName);
        Assert.DoesNotContain("card-spring", summaryCard.ClassName);
        Assert.DoesNotContain("hover:-translate-y-0.5", summaryCard.ClassName);
        Assert.DoesNotContain("hover:shadow-card-hover", summaryCard.ClassName);

        // The search Card root is the page's only div with both the non-hover
        // shadow and the p-4 spacing Class (the summary card uses p-5, the
        // table container uses shadow-md).
        var searchCard = cut.Find("div.p-4.shadow-card");
        Assert.Contains("transition-all duration-200", searchCard.ClassName);
        Assert.DoesNotContain("card-spring", searchCard.ClassName);
        Assert.DoesNotContain("hover:-translate-y-0.5", searchCard.ClassName);
        Assert.DoesNotContain("hover:shadow-card-hover", searchCard.ClassName);
    }

    [Fact]
    public void CategoryFilter_SelectHasAccessibleName()
    {
        // bug-missing-accessible-names-and-labels: the inventory category <select> renders
        // without a visible caption, so its accessible name is the aria-label (same
        // convention as the POS category filter in ProductSearch).
        SetupProducts(MakeProduct(name: "Manzanas"));

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Equal("Filtrar por categoría", cut.Find("select").GetAttribute("aria-label"));
    }

    [Fact]
    public void ProductWithOutOfRangeTaxRate_ShowsWarningBadge()
    {
        SetupProducts(
            MakeProduct(name: "Manzanas", taxRate: 10m),
            MakeProduct(name: "Plátanos", taxRate: 0.21m));

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // The legacy fraction 10 renders as a 1000% warning chip so the manager can
        // open the product and correct it (bug-product-form-tax-rate-percent-trap).
        var warning = cut.Find("[data-testid='inventory-tax-rate-warning']");
        Assert.Contains("1000%", warning.TextContent);
        Assert.Single(cut.FindAll("[data-testid='inventory-tax-rate-warning']"));
    }

    [Fact]
    public void OutOfRangeTaxRateChip_RendersDisplayFormattedPercent()
    {
        // bug-inventory-tax-chip-uses-input-formatter-as-display-text: the chip is a
        // display label, so it renders the tax-rate display convention ("0.###" of the
        // stored fraction's percentage) and never the number-input formatter, whose
        // output keeps the raw stored scale ("1012.3456%").
        SetupProducts(MakeProduct(name: "Manzanas", taxRate: 10.123456m));

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var warning = cut.Find("[data-testid='inventory-tax-rate-warning']");
        Assert.Contains("1012.346%", warning.TextContent);
    }

    [Fact]
    public void ValidTaxRates_ShowNoWarningBadge()
    {
        SetupProducts(MakeProduct(name: "Manzanas", taxRate: 0.21m), MakeProduct(name: "Plátanos", taxRate: 0m));

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='inventory-tax-rate-warning']"));
    }

    [Fact]
    public void EmptyProducts_ShowsEmptyTable()
    {
        SetupProducts();

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("tbody tr")));
        Assert.DoesNotContain("Manzanas", cut.Markup);
    }

    [Fact]
    public void EditProduct_OpensFormModal_AndSave_InvokesUpdateService()
    {
        var product = MakeProduct(name: "Manzanas");
        SetupProducts(product);
        _productService
            .Setup(s => s.UpdateProductAsync(It.IsAny<Guid>(), It.IsAny<UpdateProductRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = product.Id });

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find("button[title=\"Editar producto\"]").Click();
        cut.WaitForAssertion(() => Assert.Contains("Editar producto", cut.Markup));

        cut.Find("#pfm-name").Input("Manzanas Premium");

        cut.Find("button[type=\"submit\"]").Click();

        cut.WaitForAssertion(() =>
            _productService.Verify(s => s.UpdateProductAsync(product.Id,
                It.Is<UpdateProductRequest>(r => r.Name == "Manzanas Premium"), It.IsAny<CancellationToken>()), Times.Once));

        Assert.Contains("Producto actualizado", cut.Markup);
    }

    [Fact]
    public void CreateProduct_FromPicker_OpensFormModal_AndSave_InvokesCreateService()
    {
        var createdId = Guid.NewGuid();
        SetupProducts();
        _productService
            .Setup(s => s.GetCatalogAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductCatalogDto>>(
                new PaginatedResponse<ProductCatalogDto> { Items = new List<ProductCatalogDto>() },
                false, false, null, false));
        _productService
            .Setup(s => s.CreateProductAsync(It.IsAny<CreateProductRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetailDto { Id = createdId, Name = "Nuevo Producto" });
        _productClientService
            .Setup(s => s.AddStoreProductAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = Render<Inventory>();

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar producto")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Catálogo global de productos", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar nuevo")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Código de barras", cut.Markup));

        cut.Find("#pfm-name").Input("Nuevo Producto");
        cut.Find("#pfm-price").Input("15.50");
        cut.Find("#pfm-category").Change(_categoryId.ToString());

        cut.Find("button[type=\"submit\"]").Click();

        cut.WaitForAssertion(() =>
            _productService.Verify(s => s.CreateProductAsync(
                It.Is<CreateProductRequest>(r => r.Name == "Nuevo Producto" && r.CategoryId == _categoryId), It.IsAny<CancellationToken>()), Times.Once));
        _productClientService.Verify(s => s.AddStoreProductAsync(_storeId, createdId, It.IsAny<CancellationToken>()), Times.Once);

        Assert.Contains("Producto creado", cut.Markup);
    }

    // 973 S2b follow-up: the restock deep-link (?productId=) must not open the
    // stock editor in a read-only store — no silent half-opened editor.
    // 973 S2b follow-up: the invalid-tax chip tooltip must not tell a read-only
    // manager to open an editor that is gone.
    [Fact]
    public void T_ui_s2b_ReadOnly_TaxWarningTooltipDoesNotInviteEditing()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        // Stored percent outside 0..100 -> TaxRateSemantics flags it as invalid.
        SetupProducts(MakeProduct(name: "Manzanas", taxRate: 1000m));

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.Contains("No se puede corregir mientras la tienda esté en solo lectura.", cut.Markup);
        Assert.DoesNotContain("Editá el producto para corregirla.", cut.Markup);
    }

    [Fact]
    public void T_ui_s2b_ReadOnly_TargetProductDeepLinkOpensNoStockEditor()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);
        NavigateTo($"/inventory/products?productId={product.Id}");

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Editar stock:", cut.Markup);
        _productService.Verify(s => s.GetProductAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void TargetProductInCurrentResults_OpensStockModal()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);
        NavigateTo($"/inventory/products?productId={product.Id}");

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));
        var stockInput = cut.Find(".glass-modal input[type=\"number\"]");
        Assert.Equal($"{product.Stock}", stockInput.GetAttribute("value"));
    }

    [Fact]
    public void TargetProductAbsentFromCurrentResults_SearchesByBarcode_AndOpensStockModal()
    {
        var other = MakeProduct(name: "Manzanas", stock: 8);
        var target = MakeProduct(name: "Objetivo", stock: 3, barcode: "998877");
        SetupSearchableProducts(new[] { other }, target);

        _productService
            .Setup(s => s.GetProductAsync(target.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<ProductDto>(target, false, false, null, false));

        NavigateTo($"/inventory/products?productId={target.Id}");

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Objetivo", cut.Markup));
        var searchBox = cut.Find("input[placeholder=\"Buscar por nombre o código...\"]");
        Assert.Equal(target.Barcode, searchBox.GetAttribute("value"));
    }

    [Fact]
    public void TargetProductWithoutBarcode_SearchesByName_AndOpensStockModal()
    {
        var target = MakeProduct(name: "Producto Sin Código", stock: 3, barcode: null);
        SetupSearchableProducts(new ProductDto[0], target);

        _productService
            .Setup(s => s.GetProductAsync(target.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<ProductDto>(target, false, false, null, false));

        NavigateTo($"/inventory/products?productId={target.Id}");

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Producto Sin Código", cut.Markup));
        var searchBox = cut.Find("input[placeholder=\"Buscar por nombre o código...\"]");
        Assert.Equal(target.Name, searchBox.GetAttribute("value"));
    }

    [Fact]
    public void WithoutProductId_NoStockModalAutoOpens()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);

        var cut = Render<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.DoesNotContain("Editar stock:", cut.Markup);
        Assert.DoesNotContain(cut.FindAll(".glass-modal"), m => m.TextContent.Contains("Editar stock"));
    }

    [Fact]
    public void StockModal_Open_FocusesStockInput()
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public void StockModal_EnterKey_SavesAndCloses()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);
        _inventoryService
            .Setup(s => s.UpdateInventoryAsync(_storeId, product.Id, It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        var stockInput = cut.Find(".glass-modal input[type=\"number\"]");
        stockInput.Input("15");
        stockInput.KeyDown(Key.Enter);

        cut.WaitForAssertion(() =>
            _inventoryService.Verify(s => s.UpdateInventoryAsync(_storeId, product.Id,
                It.Is<UpdateInventoryDto>(d => d.Stock == 15), It.IsAny<CancellationToken>()), Times.Once));

        Assert.DoesNotContain("Editar stock:", cut.Markup);
        Assert.Contains("Stock actualizado", cut.Markup);
        Assert.Contains("15", cut.FindAll("tbody tr")[0].TextContent);
    }

    [Fact]
    public void StockModal_EnterKey_BindsOnInput_SavesTypedValueWithoutPriorChange()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);
        _inventoryService
            .Setup(s => s.UpdateInventoryAsync(_storeId, product.Id, It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        var stockInput = cut.Find(".glass-modal input[type=\"number\"]");
        stockInput.Input("15");
        stockInput.KeyDown(Key.Enter);

        cut.WaitForAssertion(() =>
            _inventoryService.Verify(s => s.UpdateInventoryAsync(_storeId, product.Id,
                It.Is<UpdateInventoryDto>(d => d.Stock == 15), It.IsAny<CancellationToken>()), Times.Once));
    }

    [Fact]
    public void PriceModal_SaveButton_PersistsAndUpdatesTableRow()
    {
        var product = MakeProduct(name: "Manzanas", price: 10m);
        SetupProducts(product);
        _pricingService
            .Setup(s => s.UpdateStoreProductPriceAsync(_storeId, product.Id, It.IsAny<UpdateStoreProductPriceRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("tbody tr")[0].Children[2].Click();
        cut.WaitForAssertion(() => Assert.Contains("Editar precio: Manzanas", cut.Markup));

        var priceInput = cut.Find(".glass-modal input[type=\"number\"]");
        priceInput.Input("12.50");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Guardar").Click();

        cut.WaitForAssertion(() =>
            _pricingService.Verify(s => s.UpdateStoreProductPriceAsync(_storeId, product.Id,
                It.Is<UpdateStoreProductPriceRequest>(r => r.Price == 12.50m), It.IsAny<CancellationToken>()), Times.Once));

        Assert.DoesNotContain("Editar precio:", cut.Markup);
        Assert.Contains("Precio actualizado", cut.Markup);
        Assert.Contains("$12,50", cut.FindAll("tbody tr")[0].TextContent);
    }

    [Fact]
    public void PriceModal_EnterKey_SavesAndCloses()
    {
        var product = MakeProduct(name: "Manzanas", price: 10m);
        SetupProducts(product);
        _pricingService
            .Setup(s => s.UpdateStoreProductPriceAsync(_storeId, product.Id, It.IsAny<UpdateStoreProductPriceRequest>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("tbody tr")[0].Children[2].Click();
        cut.WaitForAssertion(() => Assert.Contains("Editar precio: Manzanas", cut.Markup));

        var priceInput = cut.Find(".glass-modal input[type=\"number\"]");
        priceInput.Input("12.5");
        priceInput.KeyDown(Key.Enter);

        cut.WaitForAssertion(() =>
            _pricingService.Verify(s => s.UpdateStoreProductPriceAsync(_storeId, product.Id,
                It.Is<UpdateStoreProductPriceRequest>(r => r.Price == 12.50m), It.IsAny<CancellationToken>()), Times.Once));

        Assert.DoesNotContain("Editar precio:", cut.Markup);
    }

    [Fact]
    public void PriceModal_EscapeKey_ClosesWithoutSaving()
    {
        var product = MakeProduct(name: "Manzanas", price: 10m);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("tbody tr")[0].Children[2].Click();
        cut.WaitForAssertion(() => Assert.Contains("Editar precio: Manzanas", cut.Markup));

        cut.Find(".glass-modal input[type=\"number\"]").KeyDown(Key.Escape);

        Assert.DoesNotContain("Editar precio:", cut.Markup);
        _pricingService.Verify(s => s.UpdateStoreProductPriceAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<UpdateStoreProductPriceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void StockModal_EscapeKey_ClosesWithoutSaving()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        cut.Find(".glass-modal input[type=\"number\"]").KeyDown(Key.Escape);

        Assert.DoesNotContain("Editar stock:", cut.Markup);
        _inventoryService.Verify(s => s.UpdateInventoryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void StockModal_ShowsWholeNumber_WhenStockHasTrailingZeros()
    {
        var product = MakeProduct(name: "Manzanas", stock: 85.000m);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        var stockInput = cut.Find(".glass-modal input[type=\"number\"]");
        Assert.Equal("85", stockInput.GetAttribute("value"));
    }

    [Fact]
    public void StockModal_WeightStock_PreservesDecimals()
    {
        var product = MakeProduct(name: "Queso", stock: 15.350m);
        product = product with { UnitType = "Weight" };
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Queso", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Queso", cut.Markup));

        var stockInput = cut.Find(".glass-modal input[type=\"number\"]");
        Assert.Equal("15.35", stockInput.GetAttribute("value"));
    }

    [Fact]
    public void StockModal_InvalidInput_ShowsErrorAndDoesNotSave()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);
        _inventoryService
            .Setup(s => s.UpdateInventoryAsync(_storeId, product.Id, It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        var stockInput = cut.Find(".glass-modal input[type=\"number\"]");
        stockInput.Input("");
        stockInput.KeyDown(Key.Enter);

        // Unified invalid-input feedback contract (spec invalid-input-feedback-144):
        // an empty commit on this save-guarded modal is a parse rejection — the
        // inline role="alert" explains it, the field keeps the raw (emptied) text
        // instead of the old silent revert to the current stock, and no save fires.
        Assert.Contains("Editar stock: Manzanas", cut.Markup);
        var rejectedInput = cut.Find(".glass-modal input[type=\"number\"]");
        Assert.Equal("", rejectedInput.GetAttribute("value"));
        Assert.Equal("true", rejectedInput.GetAttribute("aria-invalid"));
        var error = cut.Find("[data-testid='stock-modal-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("stock válido", error.TextContent);
        Assert.Equal(rejectedInput.GetAttribute("aria-describedby"), error.GetAttribute("id"));
        _inventoryService.Verify(s => s.UpdateInventoryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<UpdateInventoryDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void TappingStockCell_OpensStockModal_NoInlineInput()
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        OpenStockModalForFirstProduct(cut);
        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));

        Assert.Empty(cut.FindAll("tbody input[type=\"number\"]"));
    }

    // ---- Keyboard path to the editor modals (bug-manager-mouse-only-interactive-elements)
    // The price/stock cells were mouse-only (click handlers, no tabindex, no key
    // handling). The whole cell is the click target, so the cell is the keyboard
    // path too: tabindex="0" on the container td (table semantics kept) and
    // Enter/Space must open the same editor modal a click opens.

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void PriceCell_Focusable_AndEnterSpaceActivation_OpensPriceModal(string key)
    {
        var product = MakeProduct(name: "Manzanas", price: 10m);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Equal("0", cut.FindAll("tbody tr")[0].Children[2].GetAttribute("tabindex"));

        // Find+dispatch on the renderer's sync context (bUnit guidance): a queued
        // re-render (e.g. the busy-flag update trailing the load) invalidates
        // handler ids captured before it, so the element must be found at dispatch
        // time. Same rationale as the existing click tests, which find-then-click
        // in one statement.
        cut.InvokeAsync(() => cut.FindAll("tbody tr")[0].Children[2].KeyDown(key));

        cut.WaitForAssertion(() => Assert.Contains("Editar precio: Manzanas", cut.Markup));
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void StockCell_Focusable_AndEnterSpaceActivation_OpensStockModal(string key)
    {
        var product = MakeProduct(name: "Manzanas", stock: 8);
        SetupProducts(product);

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Equal("0", cut.FindAll("tbody tr")[0].Children[3].GetAttribute("tabindex"));

        cut.InvokeAsync(() => cut.FindAll("tbody tr")[0].Children[3].KeyDown(key));

        cut.WaitForAssertion(() => Assert.Contains("Editar stock: Manzanas", cut.Markup));
    }

    [Fact]
    public void PriceAndStockCells_NonActivationKey_DoNotOpenEditorModals()
    {
        SetupProducts(MakeProduct(name: "Manzanas", price: 10m, stock: 8));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.InvokeAsync(() =>
        {
            var row = cut.FindAll("tbody tr")[0];
            row.Children[2].KeyDown("ArrowDown");
            row.Children[3].KeyDown("ArrowDown");
        });

        Assert.DoesNotContain("Editar precio:", cut.Markup);
        Assert.DoesNotContain("Editar stock:", cut.Markup);
    }

    // ---- OpenSpec add-shared-pagernav-component, task 3.2: the inventory
    // table footer is the shared PagerNav (data-testid="inventory-pagination"). ----

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages()
    {
        SetupPagedProducts(totalPages: 3, MakeProduct(name: "Manzanas"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var nav = cut.Find("nav[data-testid='inventory-pagination']");
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));
        Assert.Contains("Mostrando página 1 de 3", nav.TextContent);
    }

    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        SetupPagedProducts(totalPages: 1, MakeProduct(name: "Manzanas"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='inventory-pagination']"));
    }

    [Fact]
    public void SiguienteDisabled_OnLastPage()
    {
        SetupPagedProductsForPage(1, totalPages: 2, MakeProduct(name: "Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 2, MakeProduct(name: "Plátanos Página 2"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find("nav[data-testid='inventory-pagination'] button:last-child").Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut.Markup));

        var buttons = cut.FindAll("nav[data-testid='inventory-pagination'] button").ToList();
        Assert.False(buttons[0].IsDisabled());
        Assert.True(buttons[^1].IsDisabled());
    }

    // ---- task-issue-4: load flag + stale-response guard --------------------
    // Inventory now reports its loads to PagerNav (IsBusy) and discards
    // superseded responses (same pattern as StorefrontPaginationTest).

    private void SetupDelayedProductsForPage(int page, TaskCompletionSource gate, int totalPages, params ProductDto[] items)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await gate.Task;
                return new QueryResult<PaginatedResponse<ProductDto>>(
                    new PaginatedResponse<ProductDto>
                    {
                        Items = items.ToList().AsReadOnly(),
                        TotalCount = totalPages * 20,
                        PageSize = 20,
                    },
                    isLoading: false, isError: false, error: null, isStale: false);
            });
    }

    [Fact]
    public void PagerButtons_DisabledAndNavAriaBusy_WhileTransitionInFlight()
    {
        var gate = new TaskCompletionSource();
        SetupPagedProductsForPage(1, totalPages: 2, MakeProduct(name: "Manzanas"));
        SetupDelayedProductsForPage(2, gate, totalPages: 2, MakeProduct(name: "Plátanos Página 2"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find("nav[data-testid='inventory-pagination'] button:last-child").Click();

        // Request in flight: nav announces busy, both controls disabled.
        cut.Render();
        var nav = cut.Find("nav[data-testid='inventory-pagination']");
        Assert.Equal("true", nav.GetAttribute("aria-busy"));
        foreach (var button in nav.QuerySelectorAll("button"))
        {
            Assert.True(button.IsDisabled());
        }

        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut.Markup));

        cut.Render();
        Assert.Equal("false", cut.Find("nav[data-testid='inventory-pagination']").GetAttribute("aria-busy"));
    }

    [Fact]
    public void StaleProductsResponse_Discarded_WhenNewerLoadSupersedes()
    {
        var gate = new TaskCompletionSource();
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct(name: "Manzanas"));
        SetupDelayedProductsForPage(2, gate, totalPages: 3, MakeProduct(name: "Viejo Producto Página 2"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Page 2 requested; response held in flight by the gate.
        cut.Find("nav[data-testid='inventory-pagination'] button:last-child").Click();

        // A category change supersedes the in-flight page-2 load (back to page 1).
        cut.Find("select").Change(_categoryId.ToString());
        cut.WaitForAssertion(() =>
        {
            cut.Render();
            Assert.Equal("false", cut.Find("nav[data-testid='inventory-pagination']").GetAttribute("aria-busy"));
        });

        // The superseded page-2 response lands late; it must never reach the
        // grid, and neither its arrival nor its cancellation may surface as an
        // error toast.
        gate.SetResult();
        cut.WaitForAssertion(() => cut.Render());

        Assert.Contains("Manzanas", cut.Markup);
        Assert.DoesNotContain("Viejo Producto Página 2", cut.Markup);
        Assert.DoesNotContain("Error al cargar productos", cut.Markup);
    }

    // Task-replace-remaining-systemtimerstimer-debounces: the search debounce is a
    // Task.Delay through the injected TimeProvider, so a FakeTimeProvider (registered
    // before render) makes the 500 ms quiet period fully deterministic — the same
    // pattern as StorefrontPageTest's DebouncedSearch tests.
    [Fact]
    public async Task DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        SetupProducts(MakeProduct(name: "Manzanas"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Three rapid keystrokes: each must cancel the previous pending delay.
        // Each keystroke waits for DELIVERY (the seam reference is reassigned
        // synchronously inside the handler) before touching the fake clock: under
        // full-suite load bUnit can post the handler, and advancing before it runs
        // shifts the quiet period past the test's advances (the live-dumped stall in
        // bug-webtests-full-suite-flakes-under-load).
        var search = cut.Find("input[placeholder='Buscar por nombre o código...']");
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("m"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: cut.Instance.SearchDebounceTaskForTests);
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("ma"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: seam);
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("man"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: seam);

        // 300 ms after the last keystroke the quiet period is not yet complete:
        // no load may have started for the final term.
        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        cut.Render();
        Assert.Equal(0, CountProductCalls("man"));

        // Completing the 500 ms quiet period fires exactly one load for the last
        // term. The delay continuation is asynchronous, so instead of polling the
        // mock on a wall clock (which lost the race under full-suite parallel load),
        // advance the fake clock and await the component's debounce task itself
        // (task-port-deterministic-debounce-seam-to-inventorypagetest, mirroring the
        // StorefrontPageTest pattern): RunDebouncedSearchLoadAsync only completes
        // after InvokeAsync(LoadProducts) has run, and LoadProducts records the
        // fetch invocation synchronously before its first await.
        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        // AwaitSeam bounds the await so CPU starvation fails the test instead of
        // hanging the whole runner (task-bound-debounce-seam-await-under-load).
        await seam.AwaitSeam();

        Assert.Equal(1, CountProductCalls("man"));
    }

    // Task-replace-remaining-systemtimerstimer-debounces: disposing mid-debounce
    // cancels the pending delay (linked to disposeCts), so advancing the clock
    // afterwards must neither fetch nor throw — the debounce task observes
    // cancellation and exits silently.
    [Fact]
    public async Task DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        SetupProducts(MakeProduct(name: "Manzanas"));

        var cut = Render<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Deliver the keystroke (seam rescheduled) before disposing, so a late
        // posted handler cannot race the disposal's cancellation
        // (bug-webtests-full-suite-flakes-under-load).
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("input[placeholder='Buscar por nombre o código...']").Input("manzanas"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: cut.Instance.SearchDebounceTaskForTests);
        // Dispose before the quiet period completes; the pending delay must cancel.
        // Disposed directly on the component (cut.Dispose tears down the renderer)
        // so the page's IDisposable.Dispose is what runs here.
        cut.Instance.Dispose();
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));

        // Harden against the async-continuation race (same rationale as the rapid
        // keystrokes test): await the debounce task to quiescence instead of a bare
        // Task.Yield. RunDebouncedSearchLoadAsync swallows the expected
        // OperationCanceledException, so this completes normally whether the delay
        // was cancelled or (regression) allowed to run.
        var debounceTask = await seam.AwaitSeam();

        Assert.True(debounceTask.IsCompleted);
        Assert.Equal(0, CountProductCalls("manzanas"));
    }

    // Number of GetProductsAsync invocations carrying an exact search term.
    private int CountProductCalls(string searchTerm) =>
        _productService.Invocations.Count(i =>
            i.Method.Name == nameof(IProductService.GetProductsAsync)
            && Equals(i.Arguments[2], searchTerm));
}
