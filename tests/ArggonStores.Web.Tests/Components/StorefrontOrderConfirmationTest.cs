using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontOrderConfirmationTest : BunitContext
{
    private static EcommerceOrderDto MakeOrder(string status = "PendingPayment", string paymentStatus = "Pending")
    {
        return new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            Total = 150.00m,
            Status = status,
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
        Assert.Contains("$150,00", cut.Markup);
        Assert.Contains("Pendiente de pago", cut.Markup);
        Assert.DoesNotContain("PendingPayment", cut.Markup);
    }

    [Theory]
    [InlineData("Draft", "Borrador")]
    [InlineData("PendingPayment", "Pendiente de pago")]
    [InlineData("Paid", "Pagada")]
    [InlineData("Cancelled", "Anulada")]
    [InlineData("Failed", "Fallida")]
    [InlineData("Fulfilled", "Completada")]
    public void RendersSpanishLabel_ForEachOrderStatus(string status, string expectedLabel)
    {
        var order = MakeOrder(status: status);
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains(expectedLabel, cut.Markup);
        Assert.DoesNotContain(status, cut.Markup);
    }

    [Theory]
    [InlineData("Pending", "Pendiente")]
    [InlineData("Authorized", "Autorizado")]
    [InlineData("Paid", "Pagado")]
    [InlineData("Failed", "Fallido")]
    [InlineData("Refunded", "Reembolsado")]
    [InlineData("Cancelled", "Anulado")]
    public void RendersSpanishLabel_ForEachPaymentStatus(string paymentStatus, string expectedLabel)
    {
        var order = MakeOrder(status: "Paid", paymentStatus: paymentStatus);
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains(expectedLabel, cut.Markup);
        Assert.DoesNotContain(paymentStatus, cut.Markup);
    }

    [Fact]
    public void FallsBackToRawString_WhenOrderStatusIsUnknown()
    {
        var order = MakeOrder(status: "SomeFutureStatus");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("SomeFutureStatus", cut.Markup);
    }

    [Fact]
    public void FallsBackToRawString_WhenPaymentStatusIsUnknown()
    {
        var order = MakeOrder(paymentStatus: "SomeFutureStatus");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("SomeFutureStatus", cut.Markup);
    }

    [Fact]
    public void ShowsPayNowButton_WhenPaymentStatusIsPending()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("Pagar ahora", cut.Markup);
    }

    [Fact]
    public void ShowsCreateAnotherButton()
    {
        var order = MakeOrder();
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("Crear otro pedido", cut.Markup);
    }

    [Fact]
    public void ClickingPayNow_FiresOnPayNow()
    {
        bool payNowFired = false;
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order)
            .Add(c => c.OnPayNow, EventCallback.Factory.Create(this, () => payNowFired = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Pagar ahora")).Click();

        Assert.True(payNowFired);
    }

    [Fact]
    public void Redirecting_ShowsSingleEllipsisMercadoPagoLabel()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order)
            .Add(c => c.IsRedirecting, true));

        Assert.Contains("Redirigiendo a Mercado Pago\u2026", cut.Markup);
        Assert.DoesNotContain("Redirigiendo a Mercado Pago...", cut.Markup);
    }

    [Fact]
    public void ClickingCreateAnother_FiresOnCreateAnother()
    {
        bool createAnotherFired = false;
        var order = MakeOrder();
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order)
            .Add(c => c.OnCreateAnother, EventCallback.Factory.Create(this, () => createAnotherFired = true)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Crear otro pedido")).Click();

        Assert.True(createAnotherFired);
    }

    // ── Pay-now gating (spec store-commerce-capabilities-140) ──

    private static PublicStoreDto MakeStore(bool mercadoPagoEnabled) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Tienda Test",
        Subdomain = "tienda-test",
        MercadoPagoEnabled = mercadoPagoEnabled
    };

    [Fact]
    public void HidesPayNow_WhenStoreHasMercadoPagoDisabled()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.Store, MakeStore(mercadoPagoEnabled: false))
            .Add(c => c.OrderConfirmation, order));

        Assert.DoesNotContain("Pagar ahora", cut.Markup);
    }

    [Fact]
    public void ShowsPayNow_WhenStoreHasMercadoPagoEnabled()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.Store, MakeStore(mercadoPagoEnabled: true))
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("Pagar ahora", cut.Markup);
    }

    [Fact]
    public void ShowsCoordinatedPaymentCopy_WhenMercadoPagoDisabled()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.Store, MakeStore(mercadoPagoEnabled: false))
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("coordinar el pago", cut.Markup);
        Assert.DoesNotContain("a través de Mercado Pago", cut.Markup);
    }

    [Fact]
    public void KeepsStandardPendingCopy_WhenMercadoPagoEnabled()
    {
        var order = MakeOrder(paymentStatus: "Pending");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.Store, MakeStore(mercadoPagoEnabled: true))
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("a través de Mercado Pago", cut.Markup);
    }

    // ── Cash pickup orders (task-pickup-cash-payment) ──

    [Fact]
    public void CashOrder_ShowsEfectivoCopy_AndHidesPayNow()
    {
        var order = MakeOrder(paymentStatus: "Pending") with { PaymentMethod = "Cash" };
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.Store, MakeStore(mercadoPagoEnabled: true))
            .Add(c => c.OrderConfirmation, order));

        Assert.Contains("¡Pedido confirmado!", cut.Markup);
        Assert.Contains("Pagás en efectivo al retirar", cut.Markup);
        // Cash orders have no MercadoPago transaction: Pagar ahora must stay
        // hidden even with MercadoPago enabled, and the coordinated-payment
        // copy does not apply either.
        Assert.DoesNotContain("Pagar ahora", cut.Markup);
        Assert.DoesNotContain("coordinar el pago", cut.Markup);
        Assert.DoesNotContain("a través de Mercado Pago", cut.Markup);
    }

    [Fact]
    public void CashOrder_Paid_HidesPayNow()
    {
        // Once collected (POS marked it paid), the cash order must never offer
        // the online payment either.
        var order = MakeOrder(paymentStatus: "Paid") with { PaymentMethod = "Cash" };
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.Store, MakeStore(mercadoPagoEnabled: true))
            .Add(c => c.OrderConfirmation, order));

        Assert.DoesNotContain("Pagar ahora", cut.Markup);
    }

    // #885: a rejected or cancelled MP payment (order and payment Failed) offers a retry.
    [Fact]
    public void ShowsPayNow_WhenPaymentFailed()
    {
        var order = MakeOrder(status: "Failed", paymentStatus: "Failed");
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order)
            .Add(c => c.ReturningFromPayment, true)
            .Add(c => c.PaymentReturnStatus, "failed"));

        Assert.Contains("Pago fallido.", cut.Markup);
        Assert.Contains("Pagar ahora", cut.Markup);
    }

    // #885: a failed payment on an order that is no longer payable (cancelled, paid)
    // never offers the retry.
    [Theory]
    [InlineData("Cancelled", "Failed")]
    [InlineData("Paid", "Paid")]
    [InlineData("Refunded", "Refunded")]
    public void HidesPayNow_WhenOrderNotRetryable(string status, string paymentStatus)
    {
        var order = MakeOrder(status: status, paymentStatus: paymentStatus);
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.DoesNotContain("Pagar ahora", cut.Markup);
    }

    // #885 (QA): while MP reviews a payment the retry is hidden and the copy explains why.
    [Fact]
    public void HidesPayNow_AndShowsReviewCopy_WhenPaymentInReview()
    {
        var order = MakeOrder() with { PaymentInReview = true };
        var cut = Render<StorefrontOrderConfirmation>(p => p
            .Add(c => c.OrderConfirmation, order));

        Assert.DoesNotContain("Pagar ahora", cut.Markup);
        Assert.Contains("Mercado Pago está revisando tu pago", cut.Find("[data-testid='order-confirmation-in-review']").TextContent);
    }
}
