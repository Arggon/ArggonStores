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
/// Expired customer token at storefront checkout
/// (task-checkout-expired-token-guest-fallback): the raw-header customer order call
/// does not participate in the session's reactive 401 recovery, and the API's
/// [AllowAnonymous] storefront order endpoint answers an expired bearer with a
/// silently guest-stamped order rather than a 401. An authenticated checkout must
/// therefore renew the session proactively (TrySilentRefreshAsync) and, when the
/// renewal fails, demand an EXPLICIT choice — never degrade to a guest order on its
/// own. Companion suite to StorefrontCheckoutTest, which pins the healthy paths.
/// </summary>
public class StorefrontCheckoutExpiredTokenTest : BunitContext
{
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceClient = new();

    private FakeCustomerSession _customerSession = new(initialToken: "stale-token");

    public StorefrontCheckoutExpiredTokenTest()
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

        _marketplaceClient
            .Setup(c => c.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<PublicStoreDto>.FromCache(new PublicStoreDto
            {
                Id = Guid.NewGuid(),
                Name = "Mi Tienda",
                Subdomain = "mi-tienda",
                DeliveryEnabled = true,
                MercadoPagoEnabled = false // keep these suites off the payment-preference stub
            }, isStale: false));

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_marketplaceClient.Object);
        // The customer session is registered per-test (each scenario drives its own
        // FakeCustomerSession); re-registering after replacing the field is what the
        // component resolves (last registration wins).
        // AddressSelector (rendered when IsAuthenticated) injects these itself.
        Services.AddSingleton(Mock.Of<IAddressService>());
    }

    private IRenderedComponent<StorefrontCheckout> RenderSignedInCheckout(string? accountsBaseUrl = null) =>
        Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.IsAuthenticated, true);
            p.Add(c => c.CustomerAccessToken, _customerSession.AccessToken);
            p.Add(c => c.AccountsBaseUrl, accountsBaseUrl);
        });

    // The checkout form defaults to Delivery (which would demand shipping fields);
    // every scenario here submits a Pickup order so validation reaches the
    // token-recovery step under test.
    private static void SwitchToPickup(IRenderedComponent<StorefrontCheckout> cut) =>
        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");

    [Fact]
    public void TerminalRecoveryFailure_ShowsExplicitState_AndCreatesNoOrder()
    {
        _customerSession = new FakeCustomerSession(initialToken: "stale-token") { RefreshSucceeds = false };
        Services.AddSingleton<ICustomerSessionState>(_customerSession);

        var cut = RenderSignedInCheckout();
        SwitchToPickup(cut);
        cut.Find("[data-testid='checkout-confirm']").Click();

        // The explicit state, not a silent guest order and not the generic order error.
        cut.WaitForAssertion(() => Assert.Contains(
            StorefrontCheckout.SessionExpiredMessage,
            cut.Find("[data-testid='checkout-session-expired']").TextContent));
        Assert.DoesNotContain("Error al crear la orden", cut.Find("[data-testid='checkout-form']").TextContent);
        _storefrontService.Verify(
            s => s.CreateOrderAsCustomerAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        // Genuine 401-shaped recovery failure ends the session (sibling contract),
        // but the order was still not placed without the shopper's say-so.
        Assert.True(_customerSession.SignedOut);
        // The submission guard is released: the shopper can act on the state.
        Assert.False(cut.Find("[data-testid='checkout-confirm']").HasAttribute("disabled"));
    }

    [Fact]
    public void RecoverableRecoveryFailure_KeepsSession_ButStillRequiresExplicitChoice()
    {
        _customerSession = new FakeCustomerSession(initialToken: "stale-token")
        {
            RefreshSucceeds = false,
            FailureIsRecoverable = true
        };
        Services.AddSingleton<ICustomerSessionState>(_customerSession);

        var cut = RenderSignedInCheckout();
        SwitchToPickup(cut);
        cut.Find("[data-testid='checkout-confirm']").Click();

        // Same explicit gate for the recoverable classification (session kept,
        // un-renewed token): sending the stale bearer would still silently degrade.
        cut.WaitForAssertion(() => Assert.Contains(
            StorefrontCheckout.SessionExpiredMessage,
            cut.Find("[data-testid='checkout-session-expired']").TextContent));
        _storefrontService.Verify(
            s => s.CreateOrderAsCustomerAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.False(_customerSession.SignedOut);
        Assert.True(_customerSession.IsRefreshFailureRecoverable);

        // The explicit state survives the parent re-renders that the recoverable
        // failure's own OnChange notification triggers: the session is KEPT holding
        // the same stale token, which must not read as "healthy again".
        cut.Render();
        Assert.Contains(
            StorefrontCheckout.SessionExpiredMessage,
            cut.Find("[data-testid='checkout-session-expired']").TextContent);
    }

    [Fact]
    public void GuestConfirm_AfterRecoveryFailure_CreatesExplicitGuestOrder()
    {
        _customerSession = new FakeCustomerSession(initialToken: "stale-token") { RefreshSucceeds = false };
        Services.AddSingleton<ICustomerSessionState>(_customerSession);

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

        SwitchToPickup(cut);
        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-session-expired']")));

        // The explicit acceptance swaps the alert for the neutral pending note.
        cut.Find("[data-testid='checkout-guest-confirm']").Click();
        Assert.Null(cut.FindAll("[data-testid='checkout-session-expired']").FirstOrDefault());
        Assert.Contains(
            StorefrontCheckout.GuestConfirmedMessage,
            cut.Find("[data-testid='checkout-guest-note']").TextContent);

        // Confirming now places the guest order — the shopper's explicit choice.
        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() => Assert.NotNull(raised));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), "mi-tienda", It.IsAny<CancellationToken>()),
            Times.Once);
        _storefrontService.Verify(
            s => s.CreateOrderAsCustomerAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void SessionHealthyAgain_ResetsGuestChoice_NextOrderIsAuthedAgain()
    {
        _customerSession = new FakeCustomerSession(initialToken: "stale-token") { RefreshSucceeds = false };
        Services.AddSingleton<ICustomerSessionState>(_customerSession);

        var cut = RenderSignedInCheckout();
        SwitchToPickup(cut);
        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-session-expired']")));
        cut.Find("[data-testid='checkout-guest-confirm']").Click();

        // The session recovers (renewal succeeds again) while the form stays open:
        // the pending guest choice must not outlive the failure that forced it. Both
        // sides of the real rotation are simulated — the session holds a renewed
        // token (ApplySignIn) and the catalog re-renders the checkout with it.
        _customerSession.RefreshSucceeds = true;
        _customerSession.ApplySignIn("new-token", new ArggonStores.Shared.Auth.CustomerDto { Id = Guid.NewGuid(), Email = "ana@test.com", FullName = "Ana" });
        cut.Render(p =>
        {
            p.Add(c => c.IsAuthenticated, true);
            p.Add(c => c.CustomerAccessToken, "new-token");
        });
        Assert.Null(cut.FindAll("[data-testid='checkout-guest-note']").FirstOrDefault());

        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.CreateOrderAsCustomerAsync(
                    It.IsAny<CreateOrderRequest>(), "fresh-token", "mi-tienda", It.IsAny<CancellationToken>()),
                Times.Once));
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void ExpiredState_OffersSignInLink_WhenAccountsHostConfigured()
    {
        _customerSession = new FakeCustomerSession(initialToken: "stale-token") { RefreshSucceeds = false };
        Services.AddSingleton<ICustomerSessionState>(_customerSession);

        var cut = RenderSignedInCheckout(accountsBaseUrl: "https://accounts.test");
        SwitchToPickup(cut);
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-session-expired']")));
        var link = cut.Find("[data-testid='checkout-login-link']");
        Assert.Equal("https://accounts.test/login", link.GetAttribute("href"));
    }

    [Fact]
    public void ExpiredState_WithoutAccountsHost_RendersNoSignInLink()
    {
        _customerSession = new FakeCustomerSession(initialToken: "stale-token") { RefreshSucceeds = false };
        Services.AddSingleton<ICustomerSessionState>(_customerSession);

        var cut = RenderSignedInCheckout();
        SwitchToPickup(cut);
        cut.Find("[data-testid='checkout-confirm']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-session-expired']")));
        Assert.Empty(cut.FindAll("[data-testid='checkout-login-link']"));
    }
}
