namespace ArggonStores.Web.Tests.Components.UI;










public class CardTest : BunitContext
{


    [Fact]
    public void DefaultUsage_RendersPlainShadowClassesWithoutHoverPop()
    {
        var cut = Render<Card>(p =>
        {
            p.Add(x => x.ChildContent, "Card under test");
            p.Add(x => x.Class, "card-under-test");
        });

        var card = cut.Find("div.card-under-test");
        Assert.Contains("Card under test", card.TextContent);
        Assert.Contains("shadow-card", card.ClassName);
        Assert.Contains("transition-all duration-200", card.ClassName);
        Assert.DoesNotContain("card-spring", card.ClassName);
        Assert.DoesNotContain("hover:-translate-y-0.5", card.ClassName);
        Assert.DoesNotContain("hover:shadow-card-hover", card.ClassName);
    }

    [Fact]
    public void HoverTrue_RendersOptInHoverPopClasses()
    {
        var cut = Render<Card>(p =>
        {
            p.Add(x => x.Hover, true);
            p.Add(x => x.ChildContent, "Card under test");
            p.Add(x => x.Class, "card-under-test");
        });

        var card = cut.Find("div.card-under-test");
        Assert.Contains("shadow-card", card.ClassName);
        Assert.Contains("card-spring", card.ClassName);
        Assert.Contains("hover:-translate-y-0.5", card.ClassName);
        Assert.Contains("hover:shadow-card-hover", card.ClassName);
    }
}
