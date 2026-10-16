using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Root entry (task-root-opens-marketplace): "/" opens the marketplace; the POS
/// moved to /pos. With the marketplace off the root falls back to the POS.
/// </summary>
public class IndexRootRedirectTest : BunitContext
{
    private static Mock<IFeatureFlags> FlagMock(bool marketplaceEnabled)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(marketplaceEnabled);
        return flags;
    }

    [Theory]
    [InlineData(true, ArggonStores.Web.Services.AppRoutes.Marketplace)]
    [InlineData(false, ArggonStores.Web.Services.AppRoutes.Home)]
    public void Root_RedirectsByMarketplaceFlag_WithoutHistoryEntry(bool marketplaceEnabled, string expected)
    {
        Services.AddSingleton(FlagMock(marketplaceEnabled).Object);

        Render<ArggonStores.Web.Pages.Index>();

        var navigation = Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.Equal(expected, navigation.Uri);
        Assert.True(navigation.Options.ReplaceHistoryEntry);
        Assert.False(navigation.Options.ForceLoad);
    }

    [Fact]
    public void PosHome_IsNoLongerTheRoot()
    {
        Assert.Equal("pos", ArggonStores.Web.Services.AppRoutes.Home);
    }
}
