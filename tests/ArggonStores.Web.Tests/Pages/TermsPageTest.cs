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
    public void Chrome_ShowsEffectiveDateWithoutDraftBanner_LinksAcuerdoAndDpa()
    {
        var cut = Render<Terms>();
        var chrome = cut.Find("section.max-w-4xl > div.rounded-3xl").TextContent;

        Assert.Contains("Vigente desde 11/12/2026", chrome);
        Assert.DoesNotContain("2026-12-11", chrome);
        Assert.DoesNotContain("Borrador", chrome);
        Assert.DoesNotContain("borrador", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);
        Assert.Contains("href=\"/acuerdo\"", cut.Markup);
        Assert.Contains("href=\"/dpa\"", cut.Markup);
        Assert.Equal(
            "Vigente desde 11/12/2026",
            MerchantAgreementVersionDisplay.FormatUserFacingLabel("2026-12-11"));
    }

    [Fact]
    public void Body_HasNoDraftMarkersPlaceholdersOrSubscriptionText()
    {
        var cut = Render<Terms>();
        var body = cut.Find("section.max-w-4xl > div.flex.flex-col").TextContent;

        Assert.DoesNotContain("PLACEHOLDER", body);
        Assert.DoesNotContain("TODO", body);
        Assert.DoesNotContain("revisión legal", body);
        Assert.DoesNotContain("pendiente de", body);
        Assert.DoesNotContain("Suscripción", body);
        Assert.DoesNotContain("suscripción", body);
        Assert.DoesNotContain("prueba gratuita", body);
    }

    [Fact]
    public void Body_IdentifiesTheProviderAndExplainsTheFreeRole()
    {
        var cut = Render<Terms>();

        Assert.Contains("Gonzalo Matias Argañaraz", cut.Markup);
        Assert.Contains("20-37956533-7", cut.Markup);
        Assert.Contains("Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba", cut.Markup);
        Assert.Contains("es gratuito para las tiendas", cut.Markup);
        Assert.Contains("no cobra comisión ni porcentaje sobre las ventas", cut.Markup);
    }

    [Fact]
    public void Body_DescribesTheBuyerWithdrawalChannel()
    {
        var cut = Render<Terms>();

        Assert.Contains("Botón de arrepentimiento", cut.Markup);
        Assert.Contains("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
        Assert.Contains("diez (10) días corridos", cut.Markup);
        Assert.Contains("lo que ocurra último", cut.Markup);
        Assert.Contains("reembolso desde su cuenta de Mercado Pago", cut.Markup);
    }
}
