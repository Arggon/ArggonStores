using ArggonStores.Web.Helpers;
using ArggonStores.Web.Pages.Public;

namespace ArggonStores.Web.Tests.Pages;

public class TermsPageTest : BunitContext
{
    public TermsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Chrome_ShowsDatedBorrador_HidesRawDraftId_LinksAcuerdoAndDpa()
    {
        var cut = Render<Terms>();
        var chrome = cut.Find("section.max-w-4xl > div.rounded-3xl").TextContent;

        Assert.Contains("Versión del 05/12/2026 (borrador)", chrome);
        Assert.DoesNotContain("2026-12-05-draft-legal4", chrome);
        Assert.DoesNotContain("draft-legal4", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);
        Assert.DoesNotContain("PLACEHOLDER", cut.Markup);
        Assert.Contains("20-37956533-7", cut.Markup);
        Assert.Contains("Gonzalo Matias Argañaraz", cut.Markup);
        Assert.Contains("Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba", cut.Markup);

        Assert.Contains("href=\"/acuerdo\"", cut.Markup);
        Assert.Contains("href=\"/dpa\"", cut.Markup);
        Assert.Equal(
            "Versión del 05/12/2026 (borrador)",
            MerchantAgreementVersionDisplay.FormatUserFacingLabel("2026-12-05-draft-legal4"));
    }
}
