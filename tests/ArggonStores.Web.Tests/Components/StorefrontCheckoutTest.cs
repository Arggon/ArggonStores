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

public class StorefrontCheckoutTest : BunitContext
{
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceClient = new();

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

        SetupStoreCapabilities(deliveryEnabled: true, mercadoPagoEnabled: true);

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_marketplaceClient.Object);
        Services.AddSingleton<ICustomerSessionState>(_customerSession);
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(TestDataTransferConsent.Disabled);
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
        Assert.Empty(cut.FindAll("[data-testid='checkout-error']"));

        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.Contains(
            "El nombre y email del cliente son requeridos.",
            cut.Find("[data-testid='checkout-form']").TextContent));
        var error = cut.Find("[data-testid='checkout-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("El nombre y email del cliente son requeridos.", error.TextContent);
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
        _cartState.Verify(c => c.ClearCartAfterOrder(), Times.Once);
        _cartState.Verify(c => c.ClearCart(), Times.Never);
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

        Assert.NotNull(cut.Find("[data-testid='checkout-fulfillment']"));
        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
                Times.Once));
    }


    [Fact]
    public void Pickup_RendersBothPaymentOptions_OnlineSelectedByDefault()
    {
        var cut = RenderCheckout();

        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");

        var online = cut.Find("[data-testid='checkout-payment-online']");
        var cash = cut.Find("[data-testid='checkout-payment-cash']");
        Assert.Contains("Pagar online (Mercado Pago)", online.TextContent);
        Assert.Contains("Efectivo al retirar", cash.TextContent);
        Assert.Contains("from-primary", online.GetAttribute("class"));
        Assert.DoesNotContain("from-primary", cash.GetAttribute("class"));
    }

    [Fact]
    public void Delivery_HidesPaymentSelector()
    {
        var cut = RenderCheckout();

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
