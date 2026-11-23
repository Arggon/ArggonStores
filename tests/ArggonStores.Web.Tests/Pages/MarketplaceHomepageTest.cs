using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;










public class MarketplaceHomepageTest : BunitContext
{
    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();

    public MarketplaceHomepageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _marketplaceService
            .Setup(s => s.GetPublicStoresAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StoreSummaryDto>>(
                new List<StoreSummaryDto>
                {
                    new() { Id = Guid.NewGuid(), Name = "Tienda Alpha", Subdomain = "tienda-alpha", Address = "Calle 1" },
                },
                false, false, null, false));

        Services.AddSingleton(_marketplaceService.Object);


        Services.AddSingleton<ILogger<Homepage>>(NullLogger<Homepage>.Instance);
        Services.AddSingleton<ILogger<Button>>(NullLogger<Button>.Instance);
    }

    private IRenderedComponent<Homepage> RenderLoadedHomepage()
    {
        var cut = Render<Homepage>();


        cut.WaitForAssertion(() => Assert.Contains("Tienda Alpha", cut.Markup));
        return cut;
    }

    [Fact]
    public void Render_ShowsHeroSearchAndLoadedStores()
    {
        var cut = RenderLoadedHomepage();

        Assert.Contains("Tu mercado,", cut.Markup);
        Assert.Contains("Explorar tiendas", cut.Markup);
        Assert.NotNull(cut.Find("input"));
        cut.WaitForAssertion(() =>
            _marketplaceService.Verify(s => s.GetPublicStoresAsync(It.IsAny<CancellationToken>()), Times.Once));
    }



    [Fact]
    public void Render_HowItWorks_DescribesOneCartPerStore()
    {
        var cut = RenderLoadedHomepage();

        Assert.Contains("Cada tienda tiene su propio carrito y su propio pedido.", cut.Markup);
        Assert.Contains(cut.FindAll("h3"), h => h.TextContent.Trim() == "Elegí en cada tienda");
        Assert.DoesNotContain("un solo carrito", cut.Markup);
    }

    [Fact]
    public void Click_ExplorarTiendas_WithSearchQuery_NavigatesToStoreSearch()
    {
        var cut = RenderLoadedHomepage();
        var navigation = Services.GetRequiredService<NavigationManager>();


        cut.Find("input").Change("leche");

        cut.Find("button").Click();

        Assert.EndsWith(
            $"{AppRoutes.MarketplaceStores}?search={Uri.EscapeDataString("leche")}",
            navigation.Uri);
    }

    [Fact]
    public void Click_ExplorarTiendas_WithEmptySearch_NavigatesToMarketplaceStores()
    {
        var cut = RenderLoadedHomepage();
        var navigation = Services.GetRequiredService<NavigationManager>();

        cut.Find("button").Click();

        Assert.EndsWith(AppRoutes.MarketplaceStores, navigation.Uri);
    }
}
