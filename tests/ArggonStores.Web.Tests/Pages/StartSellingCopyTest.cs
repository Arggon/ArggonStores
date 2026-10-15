using ArggonStores.Web.Pages.Marketplace;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// /marketplace/start-selling pricing copy: marketplace sellers pay a monthly
/// subscription, not a per-sale commission. Pins the subscription wording and
/// guards against the old "pay only for what you sell" claim coming back.
/// </summary>
public class StartSellingCopyTest : BunitContext
{
    [Fact]
    public void PricingBenefit_DescribesMonthlySubscription_NotPerSaleCommission()
    {
        var cut = Render<StartSelling>();

        Assert.Contains("Suscripción mensual fija", cut.Markup);
        Assert.Contains("abono mensual", cut.Markup);
        Assert.DoesNotContain("Sin comisión mensual", cut.Markup);
        Assert.DoesNotContain("por lo que vend", cut.Markup);
        Assert.DoesNotContain("Sin cargos fijos", cut.Markup);
    }
}
