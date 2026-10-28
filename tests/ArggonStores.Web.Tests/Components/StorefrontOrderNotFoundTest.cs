using ArggonStores.Web.Components.Storefront;

namespace ArggonStores.Web.Tests.Components;

// Bug-storefront-payment-return-fake-success: neutral guidance page for a payment
// return the app could not resolve (invalid/unknown orderId, no saved token, or a
// failed lookup). It must never claim a payment outcome nor show a confirmation
// card — only route the shopper back to the storefront or their orders.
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

        // No payment outcome and no confirmation card in the unresolved state.
        Assert.DoesNotContain("Pago confirmado", cut.Markup);
        Assert.DoesNotContain("Pago fallido", cut.Markup);
        Assert.DoesNotContain("Pagar ahora", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='order-confirmation-summary']"));
    }
}
