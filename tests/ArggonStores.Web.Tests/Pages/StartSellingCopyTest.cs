using ArggonStores.Web.Pages.Marketplace;

namespace ArggonStores.Web.Tests.Pages;

public class StartSellingCopyTest : BunitContext
{
    [Fact]
    public void PricingBenefit_DescribesFreeOpenSourceModel()
    {
        var cut = Render<StartSelling>();

        Assert.Contains("Gratis y Open Source", cut.Markup);
        Assert.Contains("AGPL-3.0", cut.Markup);
        Assert.Contains("Sin comisión por venta", cut.Markup);
        Assert.DoesNotContain("[PRECIO_PLAN]", cut.Markup);
        Assert.DoesNotContain("3 meses gratis", cut.Markup);
        Assert.DoesNotContain("Suscripción mensual", cut.Markup);
    }

    [Fact]
    public void SecurityAndDelivery_UseOnlyVerifiableClaims()
    {
        var cut = Render<StartSelling>();

        Assert.Contains("Conexión cifrada (HTTPS) y pagos procesados por Mercado Pago; no guardamos datos de tarjetas.", cut.Markup);
        Assert.Contains("Cada tienda define sus tiempos y zonas de entrega.", cut.Markup);
    }

    [Theory]
    [InlineData("Sin comisión mensual")]
    [InlineData("por lo que vend")]
    [InlineData("Sin cargos fijos")]
    [InlineData("miles de comerciantes")]
    [InlineData("Únete a miles")]
    [InlineData("testimonio")]
    [InlineData("los mejores")]
    [InlineData("★")]
    [InlineData("24/7")]
    [InlineData("a cualquier hora")]
    [InlineData("mismo día")]
    [InlineData("nivel bancario")]
    [InlineData("Entrega rápida")]
    public void RemovedClaims_DoNotComeBack(string claim)
    {
        var cut = Render<StartSelling>();

        Assert.DoesNotContain(claim, cut.Markup, StringComparison.OrdinalIgnoreCase);
    }
}
