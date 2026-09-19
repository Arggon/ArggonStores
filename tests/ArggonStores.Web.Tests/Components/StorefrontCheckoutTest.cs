using ArggonStores.Shared.Auth;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCheckout child component in isolation (OpenSpec
/// refactor-storefront-checkout-extraction, tasks 2.1/2.3): inline validation and the
/// order-created EventCallback, without rendering the whole storefront page.
/// </summary>
public class StorefrontCheckoutTest : BunitContext
{
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();

    public StorefrontCheckoutTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState.Setup(c => c.Items).Returns(new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "Manzanas", UnitPrice = 2.5m, TaxRate = 0.13m, Quantity = 1m, UnitType = "Unit" }
        }.AsReadOnly());
        _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);
        _cartState.SetupGet(c => c.CurrentCartId).Returns(Guid.NewGuid());
        _cartState.Setup(c => c.ClearCartAfterOrder()).Returns(Task.CompletedTask);

        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>()))
            .ReturnsAsync(new EcommerceOrderDto { Id = Guid.NewGuid(), OrderToken = "tok", PaymentStatus = "pending" });
        _storefrontService
            .Setup(s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse { InitPoint = "https://pay.test/init" });

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        // AddressSelector (rendered when IsAuthenticated) injects these itself.
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
    }

    private IRenderedComponent<StorefrontCheckout> RenderCheckout(
        string? prefillName = null, string? prefillEmail = null, bool isAuthenticated = false) =>
        Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, prefillName);
            p.Add(c => c.PrefillEmail, prefillEmail);
            p.Add(c => c.IsAuthenticated, isAuthenticated);
        });

    [Fact]
    public void Reveal_FocusesCustomerNameInput()
    {
        RenderCheckout();

        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public void Reveal_InvokesScrollIntoViewInterop_WithFormContainerReference()
    {
        // spec-customer-checkout-042: the reveal must scroll the form into view,
        // not only focus it. bUnit can observe the interop invocation (identifier
        // + the form container element reference); the smooth vs
        // prefers-reduced-motion behavior choice lives in the JS helper's
        // matchMedia check and is covered by the visual smoke, not here.
        RenderCheckout();

        var scroll = JSInterop.VerifyInvoke("window.scrollReveal.intoView");
        Assert.Single(scroll.Arguments);
        Assert.IsType<ElementReference>(scroll.Arguments[0]);
    }

    [Fact]
    public void Guest_PrefillParameters_FillOnlyEmptyFields()
    {
        var cut = RenderCheckout(prefillName: "Jane Doe", prefillEmail: "jane@test.com");

        Assert.Equal("Jane Doe", cut.Find("[data-testid='checkout-customer-name']").GetAttribute("value"));
        Assert.Equal("jane@test.com", cut.Find("[data-testid='checkout-customer-email']").GetAttribute("value"));
        // No AddressSelector for guests.
        Assert.Empty(cut.FindAll("[data-testid='address-selector']"));
    }

    [Fact]
    public void Delivery_MissingAddressCityProvince_ShowsInlineError_AndDoesNotCreateOrder()
    {
        var cut = RenderCheckout(prefillName: "Ana", prefillEmail: "ana@test.com");

        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.Contains(
            "Los pedidos con delivery requieren dirección, ciudad y provincia.",
            cut.Find("[data-testid='checkout-form']").TextContent));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>()),
            Times.Never);
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Never);
    }

    [Fact]
    public void MissingCustomerNameOrEmail_ShowsInlineError()
    {
        var cut = RenderCheckout();

        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.Contains(
            "El nombre y email del cliente son requeridos.",
            cut.Find("[data-testid='checkout-form']").TextContent));
    }

    [Fact]
    public void Pickup_DoesNotRequireShippingAddress()
    {
        var cut = RenderCheckout(prefillName: "Ana", prefillEmail: "ana@test.com");

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain(
            "requieren dirección",
            cut.Find("[data-testid='checkout-form']").TextContent));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(
                It.Is<CreateOrderRequest>(r => r.FulfillmentMethod == "Pickup"),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public void ValidDeliverySubmit_ClearsCart_AndRaisesOrderCreated()
    {
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-shipping-line1']").Input("Calle 1");
        cut.Find("[data-testid='checkout-shipping-city']").Input("Quito");
        cut.Find("[data-testid='checkout-shipping-state']").Input("Pichincha");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Equal("https://pay.test/init", raised!.InitPoint);
        Assert.Null(raised.PreferenceError);
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);
        // bug-issue-58: order creation consumed the server cart, so the checkout
        // clears locally without issuing a doomed DELETE round-trip.
        _cartState.Verify(c => c.ClearCartAfterOrder(), Times.Once);
        _cartState.Verify(c => c.ClearCart(), Times.Never);
        // The created order reaches the parent so the page owns the confirmation state.
        _storefrontService.Verify(
            s => s.CreateOrderAsync(
                It.Is<CreateOrderRequest>(r =>
                    r.CustomerName == "Ana" &&
                    r.ShippingAddressLine1 == "Calle 1" &&
                    r.City == "Quito" &&
                    r.StateOrProvince == "Pichincha"),
                "mi-tienda"),
            Times.Once);
    }

    [Fact]
    public void PreferenceFailure_RaisesOrderCreated_WithPreferenceError()
    {
        _storefrontService
            .Setup(s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("preference down"));

        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-shipping-line1']").Input("Calle 1");
        cut.Find("[data-testid='checkout-shipping-city']").Input("Quito");
        cut.Find("[data-testid='checkout-shipping-state']").Input("Pichincha");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Null(raised!.InitPoint);
        Assert.Contains("error al generar el enlace de pago", raised.PreferenceError);
    }

    [Fact]
    public void Authenticated_RendersAddressSelector_AndPrefillSurvivesParentRerenders()
    {
        var cut = RenderCheckout(prefillName: "Jane", isAuthenticated: true);

        cut.Find("[data-testid='checkout-customer-name']").Input("Jane Editada");
        // Parent re-renders flow parameters down (e.g. session refresh); the shopper's
        // edits must never be clobbered by the prefill.
        cut.Render();

        Assert.Equal("Jane Editada", cut.Find("[data-testid='checkout-customer-name']").GetAttribute("value"));
        Assert.NotNull(cut.Find("[data-testid='address-selector']"));
    }

    [Fact]
    public void Cancel_RaisesOnCancel()
    {
        var cancelled = false;
        var cut = Render<StorefrontCheckout>(p => p.Add(c => c.OnCancel, () => { cancelled = true; return Task.CompletedTask; }));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "Cancelar").Click();

        Assert.True(cancelled);
    }
}
