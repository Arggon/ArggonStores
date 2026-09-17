using ArggonStores.Web.Pages;
using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

// Product detail page (task-issue-20, opción B de #297): route /product/{Id} with the
// store subdomain traveling as ?store= (every storefront call is subdomain-scoped,
// issue #27). Covers: product data rendering, add-to-cart through the SAME
// IStorefrontCartState the catalog uses, the unknown-product EmptyState path, and the
// weight/unit quantity semantics.
public class ProductDetailPageTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedCart = new();

    public ProductDetailPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _marketplaceService = new Mock<IMarketplaceClientService>();
        _storefrontService = new Mock<IStorefrontService>();
        _cartState = StorefrontTestFixtures.CreateCartState(_trackedCart);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.InitializeAsync()).Returns(Task.CompletedTask);

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton<ICustomerSessionState>(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton<IAddressService>(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private void SetupProduct(StorefrontProductDto product)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductAsync(product.Id, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(product, false, false, null, false));
    }

    private void SetupProductNotFound(Guid id)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductAsync(id, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(null, false, true, null, false, 0, (int)System.Net.HttpStatusCode.NotFound));
    }

    private IRenderedComponent<ProductDetail> RenderDetail(Guid productId)
    {
        Nav.NavigateTo($"/product/{productId}?store={Subdomain}", forceLoad: false);
        return Render<ProductDetail>(p => p.Add(c => c.Id, productId));
    }

    [Fact]
    public async Task RendersProductNamePriceDescriptionAndStock()
    {
        var product = StorefrontTestFixtures.MakeProduct(
            name: "Manzanas Fuji", price: 3.25m, unitType: "Weight", availableStock: 12);
        product = product with { Description = "Dulces y crocantes" };
        SetupProduct(product);

        var cut = RenderDetail(product.Id);

        // OnParametersSetAsync does the fetch; wait for the loading skeleton to clear.
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas Fuji", cut.Find("[data-testid='product-detail-name']").TextContent));
        Assert.Contains("$3.25/kg", cut.Find("[data-testid='product-detail-price']").TextContent);
        Assert.Contains("Dulces y crocantes", cut.Find("[data-testid='product-detail-description']").TextContent);
        var stock = cut.Find("[data-testid='product-detail-stock']").TextContent;
        Assert.Contains("Disponible", stock);
    }

    [Fact]
    public async Task AddToCart_UnitProduct_InvokesCartStateWithQuantityOne()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 20);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));

        cut.Find("button[data-testid='product-detail-add']").Click();

        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
    }

    [Fact]
    public async Task AddToCart_WeightProduct_UsesStepperQuantityWithHalfKiloSteps()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 3m, unitType: "Weight", availableStock: 10);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        // Weight seed quantity is the minimum sellable increment (0.5 kg).
        cut.Find("button[data-testid='product-detail-add']").Click();
        _cartState.Verify(c => c.AddItem(product, 0.5m), Times.Once);

        // One button step adds another 0.5 kg (ButtonStep contract, same as storefront).
        cut.Find("button[aria-label='Increment']").Click();
        cut.Find("button[data-testid='product-detail-add']").Click();
        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
    }

    [Fact]
    public async Task AddToCart_SameCartStateInstance_AsStorefront()
    {
        // The page must mutate the IStorefrontCartState singleton (same cart as the
        // catalog grid), and must scope it with SetSubdomain like Storefront.razor does.
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 20);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));
        cut.Find("button[data-testid='product-detail-add']").Click();

        _cartState.Verify(c => c.SetSubdomain(Subdomain), Times.AtLeastOnce);
        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
    }

    [Fact]
    public async Task UnknownProduct_ShowsNotFoundEmptyState()
    {
        var id = Guid.NewGuid();
        SetupProductNotFound(id);

        var cut = RenderDetail(id);

        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Producto no encontrado", cut.Markup));
        Assert.Contains("El producto que buscas no existe o ya no está disponible", cut.Markup);
    }

    [Fact]
    public async Task OutOfStockProduct_ShowsAgotado_AndNoAddControl()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 3m, unitType: "Unit", inStock: false, availableStock: 0);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        Assert.Contains("Agotado", cut.Find("[data-testid='product-detail-out-of-stock']").TextContent);
        Assert.Empty(cut.FindAll("button[data-testid='product-detail-add']"));
    }
}
