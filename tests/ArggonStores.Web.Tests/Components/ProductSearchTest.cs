using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.CatalogTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class ProductSearchTest : BunitContext
{
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;
    private readonly Mock<IBarcodeScanService> _barcodeScanService;

    public ProductSearchTest()
    {
        _productService = new Mock<IProductService>();
        _categoryService = new Mock<ICategoryService>();
        _barcodeScanService = new Mock<IBarcodeScanService>();

        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success<List<CategoryListDto>>(new List<CategoryListDto>()));

        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton(_barcodeScanService.Object);
    }

    [Fact]
    public void Renders_SearchInputAndCategoryDropdown()
    {
        var cut = Render<ProductSearch>();

        Assert.NotNull(cut.Find("#pos-product-search"));
        Assert.NotNull(cut.Find("select"));
    }

    [Fact]
    public void LoadsCategories_OnInitialized()
    {
        Render<ProductSearch>();

        _categoryService.Verify(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void CategoryLoadFailure_ShowsEmptyDropdown()
    {
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("DB error"));

        var cut = Render<ProductSearch>();

        var select = cut.Find("select");
        Assert.Single(select.Children);
    }

    [Fact]
    public async Task SearchInput_TriggersDebouncedSearch()
    {
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));
    }

    [Fact]
    public void SearchLoading_ShowsBuscando()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");

        Assert.Contains("Buscando", cut.Markup);
    }

    [Fact]
    public async Task SearchResults_ShowsProductList()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto>
            {
                MakeProduct(name: "Apple", price: 1.5m),
                MakeProduct(name: "Banana", price: 2m),
            }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));
    }

    [Fact]
    public async Task UnitResult_RendersPriceWithUnitTag()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(name: "Cola 1.5l", price: 1.99m, unitType: "Unit") }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("cola");

        cut.WaitForAssertion(
            () => Assert.Contains("$1.99 / Unidad", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));
    }

    [Fact]
    public async Task WeightResult_RendersPriceWithKgTag()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(name: "Tomate", price: 3.50m, unitType: "Weight") }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("tomate");

        cut.WaitForAssertion(
            () => Assert.Contains("$3.50 / KG", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));
    }

    [Fact]
    public async Task OutOfStockResult_HasAriaDisabledAndNoDisabledAttribute()
    {
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        var result = cut.Find($"[data-testid='product-result-{outOfStockId}']");

        Assert.False(result.HasAttribute("disabled"));
        Assert.Equal("true", result.GetAttribute("aria-disabled"));
    }

    [Fact]
    public async Task OutOfStockResult_KeyboardEnter_ShowsStockToastAndDoesNotSelect()
    {
        ProductDto? selectedProduct = null;
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "Enter" });

        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        Assert.Contains("Test Product", cut.Markup);
        Assert.Null(selectedProduct);
    }

    [Fact]
    public async Task OutOfStockResult_Click_ShowsStockToastAndDoesNotSelect()
    {
        ProductDto? selectedProduct = null;
        ProductDto? weightProduct = null;
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p))
            .Add(c => c.OnWeightRequired, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => weightProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        cut.Find($"[data-testid='product-result-{outOfStockId}']").Click();

        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        Assert.Contains("Test Product", cut.Markup);
        Assert.Null(selectedProduct);
        Assert.Null(weightProduct);
    }

    [Fact]
    public async Task OutOfStockResult_RepeatedTrigger_RecreatesToastInstance()
    {
        ProductDto? selectedProduct = null;
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        var result = cut.Find($"[data-testid='product-result-{outOfStockId}']");

        result.Click();
        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        var firstToastInstance = cut.FindComponents<Toast>().Single().Instance;

        result.Click();

        cut.WaitForAssertion(
            () => Assert.NotSame(firstToastInstance, cut.FindComponents<Toast>().Single().Instance),
            timeout: TimeSpan.FromMilliseconds(2000));

        Assert.Null(selectedProduct);
    }

    [Fact]
    public async Task NoResults_ShowsNotFound()
    {
        var empty = new PaginatedResponse<ProductDto> { Items = new List<ProductDto>().AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(empty, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("unknown");

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));
    }

    // bug-pos-scan-stale-search-dropdown: the scanner's first two keystrokes
    // reach the focused search input before barcode.js classifies the burst. The
    // module reverts the DOM value, but Blazor's bound term — and the results
    // fetched for that leaked prefix — stayed stale, so the dropdown kept
    // covering the cart and swallowing clicks. An accepted scan resets the
    // search surface; nothing stale may remain.
    [Fact]
    public async Task ScanWhileSearchFocused_ClearsLeakedTermAndResultsDropdown()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(name: "Baguette") }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        // The leaked burst characters produced results for "60".
        input.Input("60");
        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")),
            timeout: TimeSpan.FromMilliseconds(2000));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")),
            timeout: TimeSpan.FromMilliseconds(2000));

        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.True(
            string.IsNullOrEmpty(cut.Find("#pos-product-search").GetAttribute("value")),
            "the leaked scan prefix must not remain in the search input");
    }

    // The scan must also cancel the pending debounce: otherwise the leaked prefix
    // issues its query after the scan and re-opens the dropdown over the cart.
    [Fact]
    public async Task ScanWhileSearchFocused_CancelsDebouncedSearchForLeakedPrefix()
    {
        var searches = 0;
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                searches++;
                return new QueryResult<PaginatedResponse<ProductDto>>(
                    new PaginatedResponse<ProductDto>
                    {
                        Items = new List<ProductDto> { MakeProduct() }.AsReadOnly()
                    },
                    false, false, null, false);
            });

        var cut = Render<ProductSearch>();
        cut.Find("#pos-product-search").Input("60");

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");

        // Past the 300 ms debounce window: the leaked prefix never issued a query.
        await Task.Delay(500);

        Assert.Equal(0, searches);
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Buscando", cut.Markup);
    }

    [Fact]
    public async Task KeyboardNavigation_Escape_ClearsSearch()
    {
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.DoesNotContain("Test Product", cut.Markup);
    }

    // bug-pos-escape-zero-result-search (spec keyboard-navigation-060): Escape
    // must clear the term and hide the results even when the search returned
    // nothing — the dropdown's "no results" state may not survive Escape.
    [Fact]
    public async Task KeyboardNavigation_Escape_ZeroResults_ClearsTermAndResults()
    {
        var empty = new PaginatedResponse<ProductDto> { Items = new List<ProductDto>().AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(empty, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("zzz-no-match");

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.True(
            string.IsNullOrEmpty(cut.Find("#pos-product-search").GetAttribute("value")),
            "Escape must clear the search term on a zero-result search");
    }

    // bug-pos-escape-zero-result-search (spec keyboard-navigation-060): Escape
    // must also clear a still-loading search, and the in-flight response may
    // not resurrect the results dropdown afterwards.
    [Fact]
    public async Task KeyboardNavigation_Escape_WhileLoading_ClearsTermAndIgnoresInFlightResponse()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("slow-term");

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.True(
            string.IsNullOrEmpty(cut.Find("#pos-product-search").GetAttribute("value")),
            "Escape must clear the search term while the search is still loading");

        // The pending response lands after Escape: the results must stay hidden.
        tcs.SetResult(new QueryResult<PaginatedResponse<ProductDto>>(
            new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() },
            false, false, null, false));
        await Task.Delay(500);

        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Test Product", cut.Markup);
        Assert.DoesNotContain("Buscando", cut.Markup);
    }

    [Fact]
    public async Task SelectUnitProduct_InvokesOnProductSelect()
    {
        ProductDto? selectedProduct = null;
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct(unitType: "Unit") }.AsReadOnly() };

        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        cut.WaitForElement("button[data-testid^=\"product-result-\"]", TimeSpan.FromMilliseconds(2000)).Click();

        cut.WaitForAssertion(() => Assert.NotNull(selectedProduct), timeout: TimeSpan.FromMilliseconds(2000));
    }

    [Fact]
    public async Task SelectWeightProduct_InvokesOnWeightRequired()
    {
        ProductDto? selectedProduct = null;
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct(unitType: "Weight") }.AsReadOnly() };

        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnWeightRequired, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));

        cut.WaitForElement("button[data-testid^=\"product-result-\"]", TimeSpan.FromMilliseconds(2000)).Click();

        cut.WaitForAssertion(() => Assert.NotNull(selectedProduct), timeout: TimeSpan.FromMilliseconds(2000));
    }

    [Fact]
    public async Task SearchError_HandlesGracefully()
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("API error"));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");

        cut.WaitForAssertion(
            () => Assert.DoesNotContain("Buscando", cut.Markup),
            timeout: TimeSpan.FromMilliseconds(2000));
    }
}
