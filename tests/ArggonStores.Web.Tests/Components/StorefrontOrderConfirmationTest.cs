using ArggonStores.Web.Components.Storefront;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontOrderConfirmationTest : BunitContext
{
    private static EcommerceOrderDto MakeOrder(string paymentStatus = "Pending")
    {
        return new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            Total = 150.00m,
            Status = "Created",
            PaymentStatus = paymentStatus,
        };
    }

    [Fact]
    public void RendersOrderDetails_WhenOrderConfirmationProvided()
    {
        var order = MakeOrder();
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains(order.Id.ToString().Substring(0, 8), cut.Markup);
        Assert.Contains("$150.00", cut.Markup);
        Assert.Contains("Created", cut.Markup);
    }

    [Fact]
    public void ShowsPayNowButton_WhenPaymentStatusIsPending()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("Pagar Ahora", cut.Markup);
    }

    [Fact]
    public void ShowsCreateAnotherButton()
    {
        var order = MakeOrder();
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("Crear Otro Pedido", cut.Markup);
    }

    [Fact]
    public void ClickingPayNow_FiresOnPayNow()
    {
        bool payNowFired = false;
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order)
            .Add(c => c.OnPayNow, EventCallback.Factory.Create(this, () => payNowFired = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Pagar Ahora")).Click();

        Assert.True(payNowFired);
    }

    [Fact]
    public void ClickingCreateAnother_FiresOnCreateAnother()
    {
        bool createAnotherFired = false;
        var order = MakeOrder();
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order)
            .Add(c => c.OnCreateAnother, EventCallback.Factory.Create(this, () => createAnotherFired = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Crear Otro Pedido")).Click();

        Assert.True(createAnotherFired);
    }
}
