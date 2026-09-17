using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Components;

public class ProductSearchTest : BunitContext
{
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;

    public ProductSearchTest()
    {
        _productService = new Mock<IProductService>();
        _categoryService = new Mock<ICategoryService>();

        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success<List<CategoryListDto>>(new List<CategoryListDto>()));

        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
    }

    private static ProductDto MakeProduct(Guid? id = null, string name = "Test Product", decimal price = 10m, int stock = 50, string unitType = "Unit", int minStock = 5)
    {
        return new ProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            UnitType = unitType,
            Price = price,
            Stock = stock,
            MinStock = minStock,
        };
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
