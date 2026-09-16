using ArggonStores.Web.Layouts;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class PublicLayoutTest : BunitContext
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

        var cut = Render<PublicLayout>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void MarketplaceDisabled_OmitsMarketplaceLinks_KeepsLoginLink()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        Assert.Empty(cut.FindAll("a[href^=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/login\"]"));
    }

    [Fact]
    public void MarketplaceEnabled_MobileMenu_RendersMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50 a[href=\"/marketplace/stores\"]"));
    }

    [Fact]
    public void MarketplaceDisabled_MobileMenu_OmitsMarketplaceLinks()
    {
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<PublicLayout>();

        cut.Find("button[aria-label=\"Abrir menú\"]").Click();

        Assert.NotEmpty(cut.FindAll(".fixed.inset-0.z-50"));
        Assert.Empty(cut.FindAll(".fixed.inset-0.z-50 a[href^=\"/marketplace\"]"));
    }

    [Fact]
    public void DarkFooter_SecondaryText_UsesAaMutedToken()
    {
        // WCAG 2.1 AA regression (bug-issue-52): text-white/30 and text-white/40 fail
        // 4.5:1 on chrome-dark/chrome-dark-hover; informational text must use text-on-dark-muted.
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<PublicLayout>();

        var footer = cut.Find("footer");
        Assert.NotEmpty(footer.QuerySelectorAll(".text-on-dark-muted"));
        Assert.DoesNotContain("text-white/30", cut.Markup);
        Assert.DoesNotContain("text-white/40", cut.Markup);
    }
}
