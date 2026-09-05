using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class MarketplaceRouteGuardTest : BunitContext
{
    private const string Marker = "<p>MARKER</p>";

    private static RouteData MarketplaceRouteData()
    {
        return new RouteData(typeof(ArggonStores.Web.Pages.Storefront), new Dictionary<string, object?>());
    }

    private static RouteData NonMarketplaceRouteData()
    {
        return new RouteData(typeof(ArggonStores.Web.Pages.Dashboard), new Dictionary<string, object?>());
    }

    private static Mock<IFeatureFlags> FlagMock(bool enabled)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(enabled);
        return flags;
    }

    [Fact]
    public void MarketplaceRoute_Disabled_RedirectsToRootAndRendersNothing()
    {
        var flags = FlagMock(enabled: false);
        Services.AddSingleton(flags.Object);

        var cut = Render<MarketplaceRouteGuard>(p => p
            .Add(c => c.RouteData, MarketplaceRouteData())
            .AddChildContent(Marker));

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Empty(cut.FindAll("p"));
        Assert.DoesNotContain("MARKER", cut.Markup);
        var navigation = Assert.Single(nav.History);
        Assert.Equal(ArggonStores.Web.Services.AppRoutes.Home, navigation.Uri);
        Assert.False(navigation.Options.ForceLoad);
    }

    [Fact]
    public void MarketplaceRoute_Enabled_RendersContentAndDoesNotNavigate()
    {
        var flags = FlagMock(enabled: true);
        Services.AddSingleton(flags.Object);

        var cut = Render<MarketplaceRouteGuard>(p => p
            .Add(c => c.RouteData, MarketplaceRouteData())
            .AddChildContent(Marker));

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Single(cut.FindAll("p"));
        Assert.Contains("MARKER", cut.Markup);
        Assert.Empty(nav.History);
    }

    [Fact]
    public void NonMarketplaceRoute_Disabled_RendersContentAndDoesNotNavigate()
    {
        var flags = FlagMock(enabled: false);
        Services.AddSingleton(flags.Object);

        var cut = Render<MarketplaceRouteGuard>(p => p
            .Add(c => c.RouteData, NonMarketplaceRouteData())
            .AddChildContent(Marker));

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Single(cut.FindAll("p"));
        Assert.Contains("MARKER", cut.Markup);
        Assert.Empty(nav.History);
    }

    [Fact]
    public void MarketplaceRoute_DisabledThenNonMarketplaceRoute_RendersContentAgain()
    {
        var flags = FlagMock(enabled: false);
        Services.AddSingleton(flags.Object);

        var cut = Render<MarketplaceRouteGuard>(p => p
            .Add(c => c.RouteData, MarketplaceRouteData())
            .AddChildContent(Marker));

        var nav = Services.GetRequiredService<BunitNavigationManager>();
        Assert.Empty(cut.FindAll("p"));
        Assert.Single(nav.History);

        cut.Render(p => p
            .Add(c => c.RouteData, NonMarketplaceRouteData())
            .AddChildContent(Marker));

        Assert.Single(cut.FindAll("p"));
        Assert.Contains("MARKER", cut.Markup);
        Assert.Single(nav.History);
    }
}
