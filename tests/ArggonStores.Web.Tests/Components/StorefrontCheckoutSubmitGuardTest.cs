using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// The in-flight guard on the storefront checkout confirm button
/// (bug-checkout-double-submit-guard; requirement "A single confirmation creates a
/// single order" in <c>spec-customer-checkout-042</c>): while an order submission is
/// awaiting the round-trip the confirm control is disabled and a second invocation is
/// a no-op, so a double-click (or a repeated Enter) can never fire a second order POST
/// against a cart the first POST already consumed (bug-issue-58). The guard must also
/// release on every exit — otherwise a stuck disabled button is its own bug.
/// Determinism (spec test-suite-determinism-129): the in-flight POST is gated by a
/// <see cref="TaskCompletionSource{TResult}"/> and observed through
/// <c>WaitForState</c>/<c>WaitForAssertion</c> — no sleeps, no polling.
/// </summary>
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

        // Both store capabilities enabled — the guard is independent of them.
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
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
    }

    private void SetupOrderAccepted() =>
        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(NewOrder());

    private static EcommerceOrderDto NewOrder() =>
        new() { Id = Guid.NewGuid(), OrderToken = "tok", PaymentStatus = "pending" };

    /// <summary>Order POSTs actually issued so far (Moq keeps them per mock instance).</summary>
    private int OrderPosts =>
        _storefrontService.Invocations.Count(i => i.Method.Name == nameof(IStorefrontService.CreateOrderAsync));

    private bool ConfirmIsDisabled(IRenderedComponent<StorefrontCheckout> cut) =>
        cut.Find(ConfirmSelector).HasAttribute("disabled");

    /// <summary>Pickup checkout (no shipping fields) so a single submit posts the order.</summary>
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
        // Gate the in-flight POST: the submission parks here until the gate opens.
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

        // Success exit: the guard releases, so the control accepts input again.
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

        // The shopper's second click (or second Enter) on the same gesture.
        cut.Find(ConfirmSelector).Click();

        // A real submission reaches the cart sync and the order POST before its first
        // await, so these counts are meaningful the moment the click returns — no wait.
        Assert.Equal(1, OrderPosts);
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);

        gate.SetResult(NewOrder());

        cut.WaitForAssertion(() => Assert.NotNull(raised));
        Assert.Equal(1, OrderPosts);
        // bug-issue-58: the single order consumed the cart exactly once.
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

        // No prefill: the inline-validation exit fires before any POST.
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

        // Retry: the released guard lets the shopper's second attempt through.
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
