using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCheckout child component in isolation (OpenSpec
/// refactor-storefront-checkout-extraction, tasks 2.1/2.3): inline validation and the
/// order-created EventCallback, without rendering the whole storefront page.
/// Store commerce capabilities (spec store-commerce-capabilities-140): the
/// component resolves the store's public payload itself and gates the delivery
/// option and the payment-preference call on it.
/// </summary>
public class StorefrontCheckoutTest : BunitContext
{
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceClient = new();

    // The checkout renews the customer session before an authenticated order
    // (task-checkout-expired-token-guest-fallback); the fake's RefreshSucceeds=true
    // default keeps the healthy-session tests on the authenticated path, handing out
    // "fresh-token" as the renewed credential.
    private readonly FakeCustomerSession _customerSession = new(initialToken: "customer-token");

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
            .Setup(s => s.CreateOrderAsCustomerAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string>(), It.IsAny<string?>()))
            .ReturnsAsync(new EcommerceOrderDto { Id = Guid.NewGuid(), OrderToken = "tok", PaymentStatus = "pending" });
        _storefrontService
            .Setup(s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse { InitPoint = "https://pay.test/init" });

        // Default: the store payload reports both capabilities enabled (mirrors
        // the pre-toggle behavior the bulk of these tests pin).
        SetupStoreCapabilities(deliveryEnabled: true, mercadoPagoEnabled: true);

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_marketplaceClient.Object);
        Services.AddSingleton<ICustomerSessionState>(_customerSession);
        // AddressSelector (rendered when IsAuthenticated) injects these itself.
        Services.AddSingleton(Mock.Of<IAddressService>());
    }

    private void SetupStoreCapabilities(bool deliveryEnabled, bool mercadoPagoEnabled)
    {
        _marketplaceClient
            .Setup(c => c.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<PublicStoreDto>.FromCache(new PublicStoreDto
            {
                Id = Guid.NewGuid(),
                Name = "Mi Tienda",
                Subdomain = "mi-tienda",
                DeliveryEnabled = deliveryEnabled,
                MercadoPagoEnabled = mercadoPagoEnabled
            }, isStale: false));
    }

    private IRenderedComponent<StorefrontCheckout> RenderCheckout(
        string? prefillName = null, string? prefillEmail = null, bool isAuthenticated = false,
        string? customerAccessToken = null) =>
        Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, prefillName);
            p.Add(c => c.PrefillEmail, prefillEmail);
            p.Add(c => c.IsAuthenticated, isAuthenticated);
            p.Add(c => c.CustomerAccessToken, customerAccessToken);
        });

    [Fact]
    public void Render_ShowsPrivacyNoticeAndLink()
    {
        // Ley 25.326 art. 6 + Res. AAIP 14/2018: notice must be visible before collection.
        var cut = RenderCheckout();

        var notice = cut.Find("[data-testid='checkout-privacy-notice']");
        Assert.Contains("Política de privacidad", notice.TextContent);
        Assert.NotEmpty(notice.QuerySelectorAll("a[href='/privacy']"));
    }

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
            "Para envío a domicilio necesitamos dirección, ciudad y provincia.",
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
    public void SignedIn_WithCustomerToken_RenewsSession_AndCreatesOrderWithFreshToken()
    {
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.IsAuthenticated, true);
            p.Add(c => c.CustomerAccessToken, _customerSession.AccessToken);
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        // bug-storefront-signed-in-orders-saved-as-guest: the signed-in checkout must send
        // the customer bearer so the API stamps CustomerId (account order history).
        // task-checkout-expired-token-guest-fallback: the bearer is the RENEWED token,
        // not the (possibly stale) parameter snapshot — the raw-header order call does
        // not participate in the session's reactive 401 recovery.
        Assert.Equal(1, _customerSession.RefreshCalls);
        _storefrontService.Verify(
            s => s.CreateOrderAsCustomerAsync(
                It.Is<CreateOrderRequest>(r => r.FulfillmentMethod == "Pickup"),
                "fresh-token", "mi-tienda", It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void Guest_WithoutCustomerToken_CreatesAnonymousOrder()
    {
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        // Guest flow unchanged (task-checkout-expired-token-guest-fallback): no
        // session renewal is attempted for a guest — the anonymous order path only.
        Assert.Equal(0, _customerSession.RefreshCalls);
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), "mi-tienda", It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(
            s => s.CreateOrderAsCustomerAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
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

    // ── Store commerce capabilities (spec store-commerce-capabilities-140) ──

    [Fact]
    public void DeliveryDisabled_HidesFulfillmentSelect_AndShowsNoShippingFields()
    {
        SetupStoreCapabilities(deliveryEnabled: false, mercadoPagoEnabled: true);

        var cut = RenderCheckout(prefillName: "Ana", prefillEmail: "ana@test.com");

        Assert.Empty(cut.FindAll("[data-testid='checkout-fulfillment']"));
        Assert.Empty(cut.FindAll("[data-testid='checkout-shipping-line1']"));
    }

    [Fact]
    public void DeliveryDisabled_SubmitsPickupOrder()
    {
        SetupStoreCapabilities(deliveryEnabled: false, mercadoPagoEnabled: true);
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(
                It.Is<CreateOrderRequest>(r => r.FulfillmentMethod == "Pickup"),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public void DeliveryEnabled_KeepsFulfillmentSelect()
    {
        SetupStoreCapabilities(deliveryEnabled: true, mercadoPagoEnabled: true);

        var cut = RenderCheckout();

        Assert.NotNull(cut.Find("[data-testid='checkout-fulfillment']"));
    }

    [Fact]
    public void FulfillmentSelect_HasVisibleLabelAsAccessibleName()
    {
        // bug-missing-accessible-names-and-labels: the caption ("Entrega") and the select
        // are wrapped in a single <label>, so the visible caption is the select's
        // accessible name — the same pattern as the name/email/phone inputs above.
        SetupStoreCapabilities(deliveryEnabled: true, mercadoPagoEnabled: true);

        var cut = RenderCheckout();
        var select = cut.Find("[data-testid='checkout-fulfillment']");

        var label = select.Closest("label");
        Assert.NotNull(label);
        Assert.Equal("Entrega", label!.QuerySelector("span")?.TextContent.Trim());
    }

    [Fact]
    public void MercadoPagoDisabled_SkipsPreference_AndRaisesOrderCreatedWithoutInitPoint()
    {
        SetupStoreCapabilities(deliveryEnabled: true, mercadoPagoEnabled: false);
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Null(raised!.InitPoint);
        // No preference failure banner either: skipping is the designed path.
        Assert.Null(raised.PreferenceError);
        _storefrontService.Verify(
            s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _cartState.Verify(c => c.ClearCartAfterOrder(), Times.Once);
    }

    [Fact]
    public void CapabilitiesLookupFailure_FailsOpen_KeepsDeliveryAndPayNow()
    {
        _marketplaceClient
            .Setup(c => c.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("public store down"));

        var cut = RenderCheckout(prefillName: "Ana", prefillEmail: "ana@test.com");

        // Fail open at the UI: the checkout renders as before and the API keeps
        // the server-side final say.
        Assert.NotNull(cut.Find("[data-testid='checkout-fulfillment']"));
        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
                Times.Once));
    }

    // ── Pickup payment choice (task-pickup-cash-payment) ─────────────────────

    [Fact]
    public void Pickup_RendersBothPaymentOptions_OnlineSelectedByDefault()
    {
        var cut = RenderCheckout();

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");

        var online = cut.Find("[data-testid='checkout-payment-online']");
        var cash = cut.Find("[data-testid='checkout-payment-cash']");
        Assert.Contains("Pagar online (Mercado Pago)", online.TextContent);
        Assert.Contains("Efectivo al retirar", cash.TextContent);
        // Online MercadoPago is the default choice: its option card carries the
        // selected (primary gradient) styling.
        Assert.Contains("from-primary", online.GetAttribute("class"));
        Assert.DoesNotContain("from-primary", cash.GetAttribute("class"));
    }

    [Fact]
    public void Delivery_HidesPaymentSelector()
    {
        var cut = RenderCheckout();

        // Default fulfillment is Delivery: online-only, no payment choice.
        Assert.Empty(cut.FindAll("[data-testid='checkout-payment-online']"));
        Assert.Empty(cut.FindAll("[data-testid='checkout-payment-cash']"));
    }

    [Fact]
    public void Delivery_SubmitsCardPaymentMethod()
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
        _storefrontService.Verify(
            s => s.CreateOrderAsync(
                It.Is<CreateOrderRequest>(r => r.PaymentMethod == "Card" && r.FulfillmentMethod == "Delivery"),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public void Pickup_SelectingCash_SubmitsCashOrder_AndSkipsPreference()
    {
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-payment-cash']").Click();
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(
                It.Is<CreateOrderRequest>(r => r.PaymentMethod == "Cash" && r.FulfillmentMethod == "Pickup"),
                It.IsAny<string?>()),
            Times.Once);
        // Cash skips the payment-preference call even though the store has
        // MercadoPago enabled: the order is collected at the counter.
        _storefrontService.Verify(
            s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Null(raised!.InitPoint);
        Assert.Null(raised.PreferenceError);
    }

    [Fact]
    public void Pickup_OnlineDefault_CreatesPreference_AndSendsCard()
    {
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(
                It.Is<CreateOrderRequest>(r => r.PaymentMethod == "Card" && r.FulfillmentMethod == "Pickup"),
                It.IsAny<string?>()),
            Times.Once);
        _storefrontService.Verify(
            s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal("https://pay.test/init", raised!.InitPoint);
    }

    [Fact]
    public void Pickup_SwitchingToDelivery_SnapsPaymentBackOnline_AndSendsCard()
    {
        var cut = RenderCheckout(prefillName: "Ana", prefillEmail: "ana@test.com");

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-payment-cash']").Click();
        cut.Find("[data-testid='checkout-fulfillment']").Change("Delivery");

        // The selector is Delivery-hidden again, and the pending cash choice
        // must not leak into a Delivery order (cash is pickup-only).
        Assert.Empty(cut.FindAll("[data-testid='checkout-payment-cash']"));

        cut.Find("[data-testid='checkout-shipping-line1']").Input("Calle 1");
        cut.Find("[data-testid='checkout-shipping-city']").Input("Quito");
        cut.Find("[data-testid='checkout-shipping-state']").Input("Pichincha");
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.CreateOrderAsync(
                    It.Is<CreateOrderRequest>(r => r.PaymentMethod == "Card"),
                    It.IsAny<string?>()),
                Times.Once));
    }
}
