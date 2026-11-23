using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Time.Testing;
using static ArggonStores.Web.Tests.Common.CatalogTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class ProductSearchTest : BunitContext
{
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;
    private readonly Mock<IBarcodeScanService> _barcodeScanService;
    private readonly FakeTimeProvider _time = new();
    private readonly BunitJSModuleInterop _outsidePointer;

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






        Services.AddSingleton<TimeProvider>(_time);


        _outsidePointer = JSInterop.SetupModule("./js/outsidePointer.js");
        _outsidePointer.SetupVoid("register", _ => true).SetVoidResult();
        _outsidePointer.SetupVoid("unregister", _ => true).SetVoidResult();
    }



    private static Task PointerDownOutsideAsync(IRenderedComponent<ProductSearch> cut)
        => cut.InvokeAsync(() => cut.Instance.OnOutsidePointerDown());



    private Task? _knownSeam;






    private async Task FireDebounceAsync(IRenderedComponent<ProductSearch> cut)
    {
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => { },
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);
        _time.Advance(TimeSpan.FromMilliseconds(300));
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

        cut.WaitForAssertion(
            () =>
            {
                var select = cut.Find("select");
                var only = Assert.Single(select.Children);
                Assert.Equal("", only.GetAttribute("value"));
            });

        _categoryService.Verify(
            s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));
    }









    [Fact]
    public async Task RapidKeystrokes_SingleQueryReflectsLastTypedValue()
    {
        var searchedTerms = new List<string?>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<int, int, string?, string?, CancellationToken>((_, _, search, _, _) => searchedTerms.Add(search))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() },
                false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");




        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("a"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("ab"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("abc"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);


        _time.Advance(TimeSpan.FromMilliseconds(300));
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        var inputAfterSearch = cut.Find("#pos-product-search");
        Assert.Multiple(
            () => Assert.Equal(new[] { "abc" }, searchedTerms),
            () => Assert.Equal("abc", inputAfterSearch.GetAttribute("value")),
            () => Assert.DoesNotContain("Buscando", cut.Markup));
    }








    [Fact]
    public async Task SearchLoading_ShowsBuscando()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup));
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("$1,99 / Unidad", cut.Markup));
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("$3,50 / KG", cut.Markup));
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "Enter" });

        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup));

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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.Find($"[data-testid='product-result-{outOfStockId}']").Click();

        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup));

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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        var result = cut.Find($"[data-testid='product-result-{outOfStockId}']");

        result.Click();
        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup));

        var firstToastInstance = cut.FindComponents<Toast>().Single().Instance;

        result.Click();

        cut.WaitForAssertion(
            () => Assert.NotSame(firstToastInstance, cut.FindComponents<Toast>().Single().Instance));

        Assert.Null(selectedProduct);
    }





    [Fact]
    public async Task OutOfStockResult_Click_InvokesOnOutOfStock_AndDoesNotSelect()
    {
        ProductDto? refused = null;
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
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto pr) => selectedProduct = pr))
            .Add(c => c.OnOutOfStock, EventCallback.Factory.Create<ProductDto>(this, (ProductDto pr) => refused = pr)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.Find($"[data-testid='product-result-{outOfStockId}']").Click();

        cut.WaitForAssertion(
            () => Assert.NotNull(refused));
        Assert.Equal(outOfStockId, refused!.Id);
        Assert.Null(selectedProduct);
        Assert.Contains("Producto sin stock", cut.Markup);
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup));
    }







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


        input.Input("60");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.True(
            string.IsNullOrEmpty(cut.Find("#pos-product-search").GetAttribute("value")),
            "the leaked scan prefix must not remain in the search input");
    }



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
        var input = cut.Find("#pos-product-search");








        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("60"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");












        _time.Advance(TimeSpan.FromMilliseconds(300));
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();




        cut.WaitForAssertion(() => Assert.DoesNotContain("Buscando", cut.Markup));
        Assert.Equal(0, searches);
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
    }
















    [Fact]
    public async Task KeyboardNavigation_Escape_HidesSuggestions_AndKeepsTerm()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));




        Assert.Empty(cut.FindAll("[role='listbox']"));
        Assert.Empty(cut.FindAll("[data-testid='pos-search-dismiss-overlay']"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("test", input.GetAttribute("value"));
    }






    [Fact]
    public async Task KeyboardNavigation_Escape_ZeroResults_HidesSuggestions_AndKeepsTerm()
    {
        var empty = new PaginatedResponse<ProductDto> { Items = new List<ProductDto>().AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(empty, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("zzz-no-match");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });





        cut.WaitForAssertion(
            () => Assert.DoesNotContain("No se encontraron productos", cut.Markup));

        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));

        Assert.Equal("zzz-no-match", input.GetAttribute("value"));
    }






    [Fact]
    public async Task KeyboardNavigation_Escape_WhileLoading_HidesSuggestions_AndKeepsTerm()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("slow-term");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });





        cut.WaitForAssertion(
            () => Assert.DoesNotContain("Buscando", cut.Markup));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));

        Assert.Equal("slow-term", input.GetAttribute("value"));







        tcs.SetResult(new QueryResult<PaginatedResponse<ProductDto>>(
            new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() },
            false, false, null, false));
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.DoesNotContain("Test Product", cut.Markup);
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.Equal("slow-term", input.GetAttribute("value"));
    }












    [Fact]
    public async Task OutsideClick_HidesSuggestions_KeepsTermAndResults_NoRefetchOnRefocus()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        cut.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["register"]));

        await PointerDownOutsideAsync(cut);

        cut.WaitForAssertion(
            () =>
            {
                Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
                Assert.Single(_outsidePointer.Invocations["unregister"]);
            });
        Assert.Equal("test", input.GetAttribute("value"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));


        input.Focus();

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));

        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }



    [Fact]
    public async Task Refocus_ReshowsEscDismissedSuggestions_WithoutKeystrokeOrRefetch()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        input.Focus();

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }




    [Fact]
    public async Task TypingAfterDismiss_ReopensSuggestions_AndSearchesDebounced()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        await PointerDownOutsideAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));



        input.Input("test2");
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));

        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("test2", input.GetAttribute("value"));

        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }




    [Fact]
    public async Task Dismissed_ComboboxReportsCollapsed_WithNonEmptyTerm_AndHighlightResets()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));


        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.WaitForAssertion(
            () => Assert.NotNull(input.GetAttribute("aria-activedescendant")));


        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Equal("test", input.GetAttribute("value"));



        input.Focus();
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-activedescendant"));

        await PointerDownOutsideAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role='listbox']"));
        Assert.Equal("test", input.GetAttribute("value"));
    }








    [Fact]
    public async Task Dismissed_ArrowKeysAndEnter_AreInert_NoInvisibleSelection()
    {
        ProductDto? selectedProduct = null;
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));






        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[aria-selected='True'], [aria-selected='true']"));
        Assert.Null(selectedProduct);




        input.Focus();
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));
        Assert.Null(selectedProduct);
        Assert.False(input.HasAttribute("aria-activedescendant"));
    }




    [Fact]
    public async Task RefocusReShow_CarriesNoStaleHighlight()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));


        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.WaitForAssertion(
            () => Assert.NotNull(input.GetAttribute("aria-activedescendant")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));

        input.Focus();
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-activedescendant"));
    }





    [Fact]
    public async Task CategoryChange_ReopensDismissedSuggestions_WithNewResults()
    {
        var categoryId = Guid.NewGuid();
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success<List<CategoryListDto>>(new List<CategoryListDto>
            {
                new() { Id = categoryId, Name = "Lácteos" }
            }));
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));


        await PointerDownOutsideAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));


        cut.WaitForAssertion(
            () => Assert.Contains(
                cut.FindAll("select option"),
                o => o.TextContent == "Lácteos"));



        cut.Find("select").Change(categoryId.ToString());
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));

        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));



        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), categoryId.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
    }





    [Fact]
    public async Task NoDismissOverlay_AndNoStackingRaise_InAnyState()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        Assert.Empty(cut.FindAll("[data-testid='pos-search-dismiss-overlay']"));
        Assert.DoesNotContain("z-50", cut.Find(".glass-search").GetAttribute("class") ?? "");

        input.Input("test");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        Assert.Empty(cut.FindAll("[data-testid='pos-search-dismiss-overlay']"));
        Assert.Empty(cut.FindAll(".fixed.inset-0"));
        Assert.DoesNotContain("z-50", cut.Find(".glass-search").GetAttribute("class") ?? "");
    }




    [Fact]
    public async Task OutsidePointer_RegistersOnOpen_UnregistersOnClose_AndOnDispose()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");


        Assert.Empty(_outsidePointer.Invocations["register"]);

        input.Input("test");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["register"]));
        Assert.IsType<ElementReference>(_outsidePointer.Invocations["register"][0].Arguments[0]);

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["unregister"]));


        await PointerDownOutsideAsync(cut);
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("test", input.GetAttribute("value"));

        input.Focus();
        cut.WaitForAssertion(() => Assert.Equal(2, _outsidePointer.Invocations["register"].Count));

        await DisposeComponentsAsync();
        Assert.Equal(2, _outsidePointer.Invocations["unregister"].Count);
    }





    [Fact]
    public async Task DrawerOpen_SuppressesPopup_EvenWhileTyping_AndDismissesOpenSuggestions()
    {
        SetupSearchResults(MakeProduct());



        void Params(ComponentParameterCollectionBuilder<CascadingValue<bool>> p, bool open) => p
            .Add(c => c.Name, "PosDrawerOpen")
            .Add(c => c.Value, open)
            .AddChildContent<ProductSearch>();

        var host = Render<CascadingValue<bool>>(p => Params(p, false));
        var input = host.Find("#pos-product-search");
        var cut = host.FindComponent<ProductSearch>();

        input.Input("test");
        await FireDebounceAsync(cut);
        host.WaitForAssertion(
            () => Assert.NotEmpty(host.FindAll("[data-testid^='product-result-']")));


        host.Render(p => Params(p, true));
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("[role='listbox']")));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("test", input.GetAttribute("value"));
        host.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["unregister"]));


        input.Focus();
        input.Input("test2");
        await FireDebounceAsync(cut);
        host.WaitForAssertion(() => Assert.Equal("test2", input.GetAttribute("value")));
        Assert.Empty(host.FindAll("[role='listbox']"));
        Assert.Empty(host.FindAll("[data-testid^='product-result-']"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));



        host.Render(p => Params(p, false));
        host.WaitForAssertion(
            () => Assert.NotEmpty(host.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.WaitForElement("button[data-testid^=\"product-result-\"]").Click();

        cut.WaitForAssertion(() => Assert.NotNull(selectedProduct));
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
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.WaitForElement("button[data-testid^=\"product-result-\"]").Click();

        cut.WaitForAssertion(() => Assert.NotNull(selectedProduct));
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
        await FireDebounceAsync(cut);






        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));

        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }

    private void SetupSearchResults(params ProductDto[] items)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto> { Items = items.ToList().AsReadOnly() },
                false, false, null, false));
    }







    [Fact]
    public void Combobox_Collapsed_InputExposesComboboxRoleWithoutPopup()
    {
        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("Buscar productos", input.GetAttribute("aria-label"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("listbox", input.GetAttribute("aria-haspopup"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role='listbox']"));
    }

    [Fact]
    public async Task Combobox_ExpandedWithResults_ExposesListboxAndOptions()
    {
        var apple = MakeProduct(name: "Apple");
        var banana = MakeProduct(name: "Banana");
        SetupSearchResults(apple, banana);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));

        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("pos-product-search-listbox", input.GetAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));

        var listbox = cut.Find("#pos-product-search-listbox");
        Assert.Equal("listbox", listbox.GetAttribute("role"));
        Assert.False(listbox.HasAttribute("hidden"));

        var options = cut.FindAll("[role='option']");
        Assert.Equal(2, options.Count);
        Assert.Equal($"pos-product-search-option-{apple.Id}", options[0].GetAttribute("id"));
        Assert.Equal($"pos-product-search-option-{banana.Id}", options[1].GetAttribute("id"));
        Assert.All(options, option => Assert.Equal("false", option.GetAttribute("aria-selected")));
        Assert.All(options, option => Assert.Equal("-1", option.GetAttribute("tabindex")));
    }

    [Fact]
    public async Task Combobox_Loading_ExpandedWithHiddenListbox()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup));



        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("pos-product-search-listbox", input.GetAttribute("aria-controls"));
        Assert.True(cut.Find("#pos-product-search-listbox").HasAttribute("hidden"));
        Assert.Empty(cut.FindAll("[role='option']"));
    }

    [Fact]
    public async Task Combobox_ZeroResults_ExpandedWithHiddenEmptyListbox()
    {
        SetupSearchResults();

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("zzz-no-match");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup));

        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("pos-product-search-listbox", input.GetAttribute("aria-controls"));
        var listbox = cut.Find("#pos-product-search-listbox");
        Assert.Equal("listbox", listbox.GetAttribute("role"));
        Assert.True(listbox.HasAttribute("hidden"));
        Assert.Empty(cut.FindAll("[role='option']"));
    }

    [Fact]
    public async Task Combobox_ArrowDown_MovesActiveDescendantAndSelectedOption()
    {
        var apple = MakeProduct(name: "Apple");
        var banana = MakeProduct(name: "Banana");
        SetupSearchResults(apple, banana);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));






        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        cut.WaitForAssertion(
            () =>
            {
                Assert.Equal($"pos-product-search-option-{apple.Id}", input.GetAttribute("aria-activedescendant"));
                Assert.Equal("true", cut.Find($"#pos-product-search-option-{apple.Id}").GetAttribute("aria-selected"));
                Assert.Equal("false", cut.Find($"#pos-product-search-option-{banana.Id}").GetAttribute("aria-selected"));
            });

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        cut.WaitForAssertion(
            () =>
            {
                Assert.Equal($"pos-product-search-option-{banana.Id}", input.GetAttribute("aria-activedescendant"));
                Assert.Equal("false", cut.Find($"#pos-product-search-option-{apple.Id}").GetAttribute("aria-selected"));
                Assert.Equal("true", cut.Find($"#pos-product-search-option-{banana.Id}").GetAttribute("aria-selected"));
            });
    }

    [Fact]
    public async Task Combobox_ArrowDownClampsAtLastOption_AndArrowUpPastFirstClearsActiveDescendant()
    {
        var apple = MakeProduct(name: "Apple");
        var banana = MakeProduct(name: "Banana");
        SetupSearchResults(apple, banana);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));







        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        cut.WaitForAssertion(
            () => Assert.Equal($"pos-product-search-option-{banana.Id}", input.GetAttribute("aria-activedescendant")));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        cut.WaitForAssertion(
            () => Assert.Equal($"pos-product-search-option-{apple.Id}", input.GetAttribute("aria-activedescendant")));


        input.KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        cut.WaitForAssertion(
            () =>
            {
                Assert.False(input.HasAttribute("aria-activedescendant"));
                Assert.All(cut.FindAll("[role='option']"), option => Assert.Equal("false", option.GetAttribute("aria-selected")));
            });
    }

    [Fact]
    public async Task Combobox_Escape_CollapsesPopupAndClearsActiveDescendant()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });




        cut.WaitForAssertion(
            () => Assert.NotNull(input.GetAttribute("aria-activedescendant")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });



        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role='listbox']"));
        Assert.Empty(cut.FindAll("[role='option']"));
    }

    [Fact]
    public void CategoryFilter_SelectHasAccessibleName()
    {



        var cut = Render<ProductSearch>();
        var select = cut.Find("select");

        Assert.Equal("Filtrar por categoría", select.GetAttribute("aria-label"));
    }








    [Fact]
    public async Task QueryResultFailure_ShowsErrorStateWithRetry_NotEmptyCopy_AndRetryRefetches()
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<PaginatedResponse<ProductDto>>("boom"));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));

        _productService.Invocations.Clear();
        SetupSearchResults(MakeProduct());

        cut.Find("[data-testid='pos-search-retry']").Click();

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='pos-search-load-error']"));

        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ThrownFetch_ShowsErrorStateWithRetry_NotEmptyCopy()
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }

    [Fact]
    public async Task FailedSearch_AfterSuccessfulOne_ClearsStaleRows_AndShowsError()
    {


        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        input.Input("different");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Test Product", cut.Markup);
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }
}
