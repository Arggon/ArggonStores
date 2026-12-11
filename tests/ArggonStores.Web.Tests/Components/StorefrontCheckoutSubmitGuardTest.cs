using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontCheckoutSubmitGuardTest : BunitContext
{
    private const string ConfirmSelector = "[data-testid='checkout-confirm']";

    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceClient = new();

    public StorefrontCheckoutSubmitGuardTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState.Setup(c => c.Items).Returns(new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "Manzanas", UnitPrice = 2.5m, TaxRate = 0.13m, Quantity = 1m, UnitType = "Unit" }
        }.AsReadOnly());
        _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);
        _cartState.SetupGet(c => c.CurrentCartId).Returns(Guid.NewGuid());
        _cartState.Setup(c => c.ClearCartAfterOrder()).Returns(Task.CompletedTask);

        SetupOrderAccepted();
        _storefrontService
            .Setup(s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse { InitPoint = "https://pay.test/init" });

        _marketplaceClient
            .Setup(c => c.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<PublicStoreDto>.FromCache(new PublicStoreDto
            {
                Id = Guid.NewGuid(),
                Name = "Mi Tienda",
                Subdomain = "mi-tienda",
                DeliveryEnabled = true,
                MercadoPagoEnabled = true
            }, isStale: false));

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_marketplaceClient.Object);
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(TestDataTransferConsent.Disabled);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
    }

    private void SetupOrderAccepted() =>
        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(NewOrder());

    private static EcommerceOrderDto NewOrder() =>
        new() { Id = Guid.NewGuid(), OrderToken = "tok", PaymentStatus = "pending" };

    private int OrderPosts =>
        _storefrontService.Invocations.Count(i => i.Method.Name == nameof(IStorefrontService.CreateOrderAsync));

    private bool ConfirmIsDisabled(IRenderedComponent<StorefrontCheckout> cut) =>
        cut.Find(ConfirmSelector).HasAttribute("disabled");

    private IRenderedComponent<StorefrontCheckout> RenderPickupCheckout(Action<StorefrontCheckoutOrderCreated>? onOrderCreated = null)
    {
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            if (onOrderCreated is not null)
            {
                p.Add(c => c.OnOrderCreated, e => { onOrderCreated(e); return Task.CompletedTask; });
            }
        });
        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        return cut;
    }

    [Fact]
    public void Confirm_IsDisabled_WhileTheOrderSubmissionIsInFlight_AndReEnabledAfterwards()
    {
        var gate = new TaskCompletionSource<EcommerceOrderDto>();
        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => gate.Task);

        StorefrontCheckoutOrderCreated? raised = null;
        var cut = RenderPickupCheckout(e => raised = e);

        cut.Find(ConfirmSelector).Click();

        cut.WaitForState(() => OrderPosts == 1);
        cut.WaitForAssertion(() => Assert.True(ConfirmIsDisabled(cut)));

        gate.SetResult(NewOrder());

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        cut.WaitForAssertion(() => Assert.False(ConfirmIsDisabled(cut)));
        Assert.Equal(1, OrderPosts);
    }

    [Fact]
    public void SecondConfirmWhileSubmitting_DoesNotFireASecondOrderPost()
    {
        var gate = new TaskCompletionSource<EcommerceOrderDto>();
        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => gate.Task);

        StorefrontCheckoutOrderCreated? raised = null;
        var cut = RenderPickupCheckout(e => raised = e);

        cut.Find(ConfirmSelector).Click();
        cut.WaitForState(() => OrderPosts == 1);
        cut.WaitForAssertion(() => Assert.True(ConfirmIsDisabled(cut)));

        cut.Find(ConfirmSelector).Click();

        Assert.Equal(1, OrderPosts);
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);

        gate.SetResult(NewOrder());

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Equal(1, OrderPosts);
        _cartState.Verify(c => c.ClearCartAfterOrder(), Times.Once);
    }

    [Fact]
    public void Guard_ReleasesAfterValidationFailure_SoTheShopperCanCorrectAndSubmit()
    {
        StorefrontCheckoutOrderCreated? raised = null;
        var cut = Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.OnOrderCreated, e => { raised = e; return Task.CompletedTask; });
        });

        cut.Find(ConfirmSelector).Click();

        cut.WaitForAssertion(() => Assert.False(ConfirmIsDisabled(cut)));
        Assert.Equal(0, OrderPosts);

        cut.Find("[data-testid='checkout-customer-name']").Input("Ana");
        cut.Find("[data-testid='checkout-customer-email']").Input("ana@test.com");
        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");
        cut.Find(ConfirmSelector).Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Equal(1, OrderPosts);
    }

    [Fact]
    public void Guard_ReleasesAfterOrderCreationFailure_AndTheFailureIsReported()
    {
        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("order endpoint down"));

        StorefrontCheckoutOrderCreated? raised = null;
        var cut = RenderPickupCheckout(e => raised = e);

        cut.Find(ConfirmSelector).Click();

        cut.WaitForAssertion(() => Assert.False(ConfirmIsDisabled(cut)));
        Assert.Null(raised);
        cut.WaitForAssertion(() => Assert.Contains(
            "Error al crear la orden",
            cut.Find("[data-testid='checkout-form']").TextContent));

        SetupOrderAccepted();
        cut.Find(ConfirmSelector).Click();

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Equal(2, OrderPosts);
    }

    [Fact]
    public void Confirm_StaysDisabledOnAnEmptyCart()
    {
        _cartState.Setup(c => c.Items).Returns(Array.Empty<CartItem>().AsReadOnly());

        var cut = RenderPickupCheckout();

        Assert.True(ConfirmIsDisabled(cut));
    }
}
