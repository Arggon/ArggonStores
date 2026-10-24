using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Page-wiring coverage for the marketplace <see cref="Homepage"/> (task-issue-17,
/// the gap that hid the #299 attribute-splat regression: no bUnit test rendered this
/// page, so an <c>@onclick</c> splatted onto <c>&lt;Button&gt;</c> went unnoticed).
/// Pattern split: <c>ButtonTest</c> covers the <see cref="Button"/> OnClick guard
/// MECHANISM; these tests cover that the PAGE wires it correctly — clicking
/// "Explorar tiendas" must invoke the wired callback and navigate via
/// <see cref="NavigationManager"/> (never a splatted onclick attribute).
/// </summary>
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
        // The page and the shared Button inject typed loggers; register no-op
        // instances so activation never depends on default service resolution.
        Services.AddSingleton<ILogger<Homepage>>(NullLogger<Homepage>.Instance);
        Services.AddSingleton<ILogger<Button>>(NullLogger<Button>.Instance);
    }

    private IRenderedComponent<Homepage> RenderLoadedHomepage()
    {
        var cut = Render<Homepage>();
        // OnInitializedAsync is async; wait for the stores grid so clicks land on
        // a fully initialized page (skeleton state resolved).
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

    // Issue #881: carts are per store (StorefrontCartState), so the "how it works"
    // copy must not promise one cart across stores.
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

        // The hero search binds via @bind (onchange), not the UI Input component.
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
