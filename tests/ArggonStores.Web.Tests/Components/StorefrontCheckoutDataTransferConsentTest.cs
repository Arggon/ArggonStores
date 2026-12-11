using ArggonStores.Shared.Privacy;
using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class StorefrontCheckoutDataTransferConsentTest : BunitContext
{
    private const string Checkbox = "[data-testid='data-transfer-consent']";
    private const string Confirm = "[data-testid='checkout-confirm']";

    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceClient = new();

    public StorefrontCheckoutDataTransferConsentTest()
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
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(NewOrder());
        _storefrontService
            .Setup(s => s.CreateOrderAsCustomerAsync(
                It.IsAny<CreateOrderRequest>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(NewOrder());
        _marketplaceClient
            .Setup(c => c.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<PublicStoreDto>.FromCache(new PublicStoreDto
            {
                Id = Guid.NewGuid(),
                Name = "Mi Tienda",
                Subdomain = "mi-tienda",
                DeliveryEnabled = true,
                MercadoPagoEnabled = false
            }, isStale: false));

        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_marketplaceClient.Object);
        Services.AddSingleton(Mock.Of<IAddressService>());
    }

    private void UseConsent(IInternationalTransferConsent consent) => Services.AddSingleton(consent);

    private static EcommerceOrderDto NewOrder() => new() { Id = Guid.NewGuid(), OrderToken = "tok", PaymentStatus = "pending" };

    private IRenderedComponent<StorefrontCheckout> RenderPickupCheckout(bool signedIn = false)
    {
        Services.AddSingleton<ICustomerSessionState>(new FakeCustomerSession(initialToken: signedIn ? "customer-token" : null));
        return Render<StorefrontCheckout>(p =>
        {
            p.Add(c => c.Subdomain, "mi-tienda");
            p.Add(c => c.PrefillName, "Ana");
            p.Add(c => c.PrefillEmail, "ana@test.com");
            p.Add(c => c.IsAuthenticated, signedIn);
            p.Add(c => c.CustomerAccessToken, signedIn ? "customer-token" : null);
        });
    }

    private void ChoosePickup(IRenderedComponent<StorefrontCheckout> cut) =>
        cut.Find("[data-testid='checkout-fulfillment']").Change("Pickup");

    private CreateOrderRequest? GuestRequest() =>
        _storefrontService.Invocations
            .Where(i => i.Method.Name == nameof(IStorefrontService.CreateOrderAsync))
            .Select(i => (CreateOrderRequest)i.Arguments[0]!)
            .SingleOrDefault();

    private CreateOrderRequest? CustomerRequest() =>
        _storefrontService.Invocations
            .Where(i => i.Method.Name == nameof(IStorefrontService.CreateOrderAsCustomerAsync))
            .Select(i => (CreateOrderRequest)i.Arguments[0]!)
            .SingleOrDefault();

    [Fact]
    public void Render_WhenTheConsentIsOn_ShowsTheUntickedCheckboxRightAboveThePrivacyNotice()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = RenderPickupCheckout();

        var checkbox = cut.Find(Checkbox);
        Assert.False(checkbox.HasAttribute("checked"));
        Assert.Equal("true", checkbox.GetAttribute("aria-required"));
        Assert.Equal(TestDataTransferConsent.ShownText, checkbox.Closest("label")!.TextContent.Trim());
        Assert.Single(cut.FindAll(Checkbox));
        Assert.Single(checkbox.Closest("label")!.QuerySelectorAll("a[href='/privacy']"));
        var consentAt = cut.Markup.IndexOf("data-transfer-consent", StringComparison.Ordinal);
        var noticeAt = cut.Markup.IndexOf("checkout-privacy-notice", StringComparison.Ordinal);
        var confirmAt = cut.Markup.IndexOf("checkout-confirm\"", StringComparison.Ordinal);
        Assert.True(consentAt > 0 && noticeAt > consentAt && confirmAt > noticeAt);
    }

    [Fact]
    public void Render_WhenTheConsentIsOff_ShowsNoCheckbox_AndSendsNoVersion()
    {
        UseConsent(TestDataTransferConsent.Disabled);

        var cut = RenderPickupCheckout();
        Assert.Empty(cut.FindAll(Checkbox));

        ChoosePickup(cut);
        cut.Find(Confirm).Click();

        cut.WaitForAssertion(() => Assert.NotNull(GuestRequest()));
        Assert.Null(GuestRequest()!.DataTransferConsentVersion);
    }

    [Fact]
    public void Submit_WithoutTicking_ShowsTheError_AndNeitherSynchronizesTheCartNorCreatesTheOrder()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = RenderPickupCheckout();
        ChoosePickup(cut);

        cut.Find(Confirm).Click();

        var error = cut.Find("[data-testid='checkout-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        cut.WaitForAssertion(() => Assert.Equal(StorefrontCheckout.MissingDataTransferConsentMessage, error.TextContent.Trim()));
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Never);
        _storefrontService.Verify(
            s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void Submit_AfterTicking_SendsThePublishedVersion_WithTheGuestOrder()
    {
        UseConsent(TestDataTransferConsent.Enabled(textVersion: "2027-02-03"));

        var cut = RenderPickupCheckout();
        ChoosePickup(cut);
        cut.Find(Checkbox).Change(true);

        cut.Find(Confirm).Click();

        cut.WaitForAssertion(() => Assert.NotNull(GuestRequest()));
        Assert.Equal("2027-02-03", GuestRequest()!.DataTransferConsentVersion);
        Assert.Equal("Ana", GuestRequest()!.CustomerName);
    }

    [Fact]
    public void SignedInSubmit_AfterTicking_SendsThePublishedVersion_WithTheCustomerOrder()
    {
        UseConsent(TestDataTransferConsent.Enabled());

        var cut = RenderPickupCheckout(signedIn: true);
        ChoosePickup(cut);
        cut.Find(Checkbox).Change(true);

        cut.Find(Confirm).Click();

        cut.WaitForAssertion(() => Assert.NotNull(CustomerRequest()));
        Assert.Equal(TestDataTransferConsent.TextVersion, CustomerRequest()!.DataTransferConsentVersion);
        Assert.Null(GuestRequest());
    }

    [Fact]
    public void ServerRejection_IsShownAsIs_AndTheCartIsKept()
    {
        UseConsent(TestDataTransferConsent.Enabled());
        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(
                400,
                $$"""{"type":"about:blank","title":"Bad Request","status":400,"detail":"{{OutdatedDetail}}","code":"{{DataTransferConsentErrorCodes.Outdated}}"}""",
                "Bad Request"));

        var cut = RenderPickupCheckout();
        ChoosePickup(cut);
        cut.Find(Checkbox).Change(true);

        cut.Find(Confirm).Click();

        cut.WaitForAssertion(() => Assert.Equal(
            OutdatedDetail,
            cut.Find("[data-testid='checkout-error']").TextContent.Trim()));
        Assert.NotNull(GuestRequest());
        _cartState.Verify(c => c.ClearCartAfterOrder(), Times.Never);
    }

    private const string OutdatedDetail =
        "El texto del consentimiento para transferir tus datos personales cambió. "
        + "Recargá la página, leelo de nuevo y volvé a marcar la casilla.";
}
