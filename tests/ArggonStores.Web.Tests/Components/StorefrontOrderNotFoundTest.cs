using ArggonStores.Web.Components.Storefront;

namespace ArggonStores.Web.Tests.Components;





public class StorefrontOrderNotFoundTest : BunitContext
{
    [Fact]
    public void RendersNeutralGuidance_WithStorefrontAndOrdersLinks()
    {
        var cut = Render<StorefrontOrderNotFound>(p => p.Add(c => c.Subdomain, "mi-tienda"));

        Assert.Contains("No encontramos este pedido", cut.Markup);
        Assert.Contains("No pudimos verificar este pedido. Si ya pagaste, mirá Mis pedidos.", cut.Markup);
        Assert.Equal(
            "/marketplace/stores/mi-tienda",
            cut.Find("[data-testid='order-not-found-storefront-link']").GetAttribute("href"));
        Assert.Equal(
            "/account/orders",
            cut.Find("[data-testid='order-not-found-orders-link']").GetAttribute("href"));


        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.DoesNotContain("Pago fallido", cut.Markup);
        Assert.DoesNotContain("Pagar ahora", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));
    }
}
