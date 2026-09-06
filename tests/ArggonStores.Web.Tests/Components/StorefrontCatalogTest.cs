using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontCatalogTest : BunitContext
{
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly Mock<IJSRuntime> _jsRuntime;

    public StorefrontCatalogTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _storefrontService = new Mock<IStorefrontService>();
        _jsRuntime = new Mock<IJSRuntime>();
        _cartState = new Mock<IStorefrontCartState>();

        _cartState
            .Setup(s => s.Items)
            .Returns(new List<CartItem>());

        _cartState
            .Setup(s => s.LineErrors)
            .Returns(new Dictionary<Guid, CartLineError>());

        _cartState
            .Setup(s => s.GetSubTotal())
            .Returns(0m);

        _cartState
            .Setup(s => s.GetTaxTotal())
            .Returns(0m);

        _cartState
            .Setup(s => s.GetTotal())
            .Returns(0m);

        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = new List<StorefrontProductDto>(),
                    TotalCount = 0,
                }, false, false, null, false));

        _jsRuntime
            .Setup(s => s.InvokeAsync<string?>(It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<object[]>()))
            .ReturnsAsync((string identifier, CancellationToken ct, object[] args) => default(string));

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_jsRuntime.Object);
    }

    private void SetupProducts(params StorefrontProductDto[] products)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = products.Length,
                    PageSize = 24,
                },
                false, false, null, false));
    }

    [Fact]
    public void ProductPriceLabels_CompositeMoneyAndUnitFormat()
    {
        var weight = new StorefrontProductDto { Id = Guid.NewGuid(), Name = "Manzanas", Price = 15.5m, TaxRate = 0.21m, UnitType = "Weight", InStock = true, AvailableStock = 50 };
        var volume = new StorefrontProductDto { Id = Guid.NewGuid(), Name = "Agua", Price = 8m, TaxRate = 0.21m, UnitType = "Volume", InStock = true, AvailableStock = 50 };
        var unit = new StorefrontProductDto { Id = Guid.NewGuid(), Name = "Pan", Price = 4.9m, TaxRate = 0.21m, UnitType = "Unit", InStock = true, AvailableStock = 50 };
        SetupProducts(weight, volume, unit);

        var cut = Render<StorefrontCatalog>(p => p
            .Add(c => c.Subdomain, "test-store"));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("$15.50/kg", cut.Find($"article[data-testid='storefront-product-{weight.Id}']").TextContent);
        Assert.Contains("$8.00/lt", cut.Find($"article[data-testid='storefront-product-{volume.Id}']").TextContent);
        Assert.Contains("$4.90/und", cut.Find($"article[data-testid='storefront-product-{unit.Id}']").TextContent);
    }

    [Fact]
    public void RendersProductGrid()
    {
        var cut = Render<StorefrontCatalog>(p => p
            .Add(c => c.Subdomain, "test-store"));

        Assert.Contains("page-storefront", cut.Markup);
        Assert.Contains("Tu Carrito", cut.Markup);
    }

    [Fact]
    public void ShowsEmptyCartMessage()
    {
        var cut = Render<StorefrontCatalog>(p => p
            .Add(c => c.Subdomain, "test-store"));

        Assert.Contains("Tu carrito está vacío", cut.Markup);
    }

    [Fact]
    public void CheckoutButtonDisabled_WhenCartIsEmpty()
    {
        var cut = Render<StorefrontCatalog>(p => p
            .Add(c => c.Subdomain, "test-store"));

        var checkoutBtn = cut.FindAll("button").First(b => b.TextContent.Contains("Finalizar Compra"));
        Assert.NotNull(checkoutBtn.GetAttribute("disabled"));
    }
}
