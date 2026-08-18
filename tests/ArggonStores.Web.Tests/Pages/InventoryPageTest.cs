using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class InventoryPageTest : TestContext
{
    private readonly Guid _storeId = Guid.NewGuid();
    private readonly Guid _categoryId = Guid.NewGuid();

    private readonly Mock<IStoreService> _storeService;
    private readonly Mock<IAuthState> _authState;
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;
    private readonly Mock<IBarcodeScanService> _barcodeScanService;

    public InventoryPageTest()
    {
        _storeService = new Mock<IStoreService>();
        _authState = new Mock<IAuthState>();
        _productService = new Mock<IProductService>();
        _categoryService = new Mock<ICategoryService>();
        _barcodeScanService = new Mock<IBarcodeScanService>();

        _authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());

        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<CategoryListDto>>(
                new List<CategoryListDto> { new() { Id = _categoryId, Name = "Frutas" } },
                isLoading: false, isError: false, error: null, isStale: false));

        _storeService
            .Setup(s => s.GetStoreInventoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<InventoryDto>>(new List<InventoryDto>(), false, false, null, false));

        Services.AddSingleton(_storeService.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton(_barcodeScanService.Object);
    }

    private ProductDto MakeProduct(Guid? id = null, string name = "Test Product", decimal price = 10m, decimal stock = 50)
    {
        return new ProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            UnitType = "Unit",
            Price = price,
            Stock = stock,
            MinStock = 5,
            IsActive = true,
            CategoryId = _categoryId,
        };
    }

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

    [Fact]
    public void Renders_ProductsFromMockedService()
    {
        SetupProducts(MakeProduct(name: "Manzanas", price: 2.5m, stock: 8), MakeProduct(name: "Plátanos", price: 1.2m, stock: 30));

        var cut = RenderComponent<Inventory>();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Plátanos", cut.Markup);
        Assert.Contains("$2.50", cut.Markup);
        Assert.Equal(2, cut.FindAll("tbody tr").Count);
        Assert.Contains("Total de Productos", cut.Markup);
    }

    [Fact]
    public void EmptyProducts_ShowsEmptyTable()
    {
        SetupProducts();

        var cut = RenderComponent<Inventory>();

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

        var cut = RenderComponent<Inventory>();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find("button[title=\"Editar producto\"]").Click();

        cut.WaitForAssertion(() => Assert.Contains("Editar Producto", cut.Markup));

        cut.FindAll(".glass-modal input[type=\"text\"]")[0].Change("Manzanas Premium");

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Guardar").Click();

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
        _storeService
            .Setup(s => s.AddStoreProductAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cut = RenderComponent<Inventory>();

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar Producto")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Catálogo Global de Productos", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar nuevo")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Código de Barras", cut.Markup));

        cut.FindAll(".glass-modal input[type=\"text\"]")[0].Change("Nuevo Producto");
        cut.FindAll(".glass-modal select")[1].Change(_categoryId.ToString());

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Guardar").Click();

        cut.WaitForAssertion(() =>
            _productService.Verify(s => s.CreateProductAsync(
                It.Is<CreateProductRequest>(r => r.Name == "Nuevo Producto" && r.CategoryId == _categoryId), It.IsAny<CancellationToken>()), Times.Once));
        _storeService.Verify(s => s.AddStoreProductAsync(_storeId, createdId, It.IsAny<CancellationToken>()), Times.Once);

        Assert.Contains("Producto creado", cut.Markup);
    }
}
