using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontCatalogTest : BunitContext
{
    private readonly Mock<IStoreService> _storeService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly Mock<IJSRuntime> _jsRuntime;

    public StorefrontCatalogTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _storeService = new Mock<IStoreService>();
        _storefrontService = new Mock<IStorefrontService>();
        _jsRuntime = new Mock<IJSRuntime>();
        _cartState = new Mock<IStorefrontCartState>();

        _cartState
            .Setup(s => s.Items)
            .Returns(new List<CartItem>());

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

        Services.AddSingleton(_storeService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_jsRuntime.Object);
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
