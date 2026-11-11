using ArggonStores.Web.Helpers;
using ArggonStores.Web.Pages.Public;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// /terms chrome: marketplace SaaS draft uses helper labels (no raw draft-legal2);
/// links to /acuerdo and /dpa.
/// </summary>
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

        Assert.Contains("Versión del 28/10/2026 (borrador)", chrome);
        Assert.DoesNotContain("2026-10-28-draft-legal2", chrome);
        Assert.DoesNotContain("draft-legal2", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);

        Assert.Contains("href=\"/acuerdo\"", cut.Markup);
        Assert.Contains("href=\"/dpa\"", cut.Markup);
        Assert.Equal(
            "Versión del 28/10/2026 (borrador)",
            MerchantAgreementVersionDisplay.FormatUserFacingLabel("2026-10-28-draft-legal2"));
    }
}
