using ArggonStores.Web.Layouts;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class PublicLayoutTest : TestContext
{
    public PublicLayoutTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static Mock<IFeatureFlags> FlagMock(bool enabled)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(enabled);
        return flags;
    }

    [Fact]
    public void MarketplaceEnabled_RendersMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = RenderComponent<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void MarketplaceDisabled_OmitsMarketplaceLinks_KeepsLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = RenderComponent<PublicLayout>();

        Assert.Empty(cut.FindAll("a[href^=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
    }

    [Fact]
    public void MarketplaceEnabled_MobileMenu_RendersMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = RenderComponent<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void MarketplaceDisabled_MobileMenu_OmitsMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = RenderComponent<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50"));
        Assert.Empty(cut.FindAll(".fixed.inset-0.z-50 a[href^=\"/marketplace\"]"));
    }
}
