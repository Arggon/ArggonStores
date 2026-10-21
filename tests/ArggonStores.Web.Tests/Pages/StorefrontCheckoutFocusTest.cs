using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Pages;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Checkout-form reveal behavior on the storefront (openspec
/// fix-storefront-checkout-scroll-focus, task 3.1, plus spec-customer-checkout-042
/// reveal scroll): revealing the checkout form must invoke FocusAsync on the
/// customer name field AND scroll the form into view.
/// </summary>
public class StorefrontCheckoutFocusTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<IAddressService> _addressService = new();

    public StorefrontCheckoutFocusTest()
    {
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());

        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = new List<StorefrontProductDto>
                    {
                        new() { Id = Guid.NewGuid(), Name = "Manzanas", Price = 2.5m, TaxRate = 0.13m, UnitType = "Unit", InStock = true }
                    }.AsReadOnly(),
                    TotalCount = 1,
                    PageSize = 24,
                },
                false, false, null, false));

        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);
        _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);

        _customerSession.Setup(s => s.InitializeAsync()).Returns(Task.CompletedTask);
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);
        _customerSession.SetupGet(s => s.Customer).Returns((CustomerDto?)null);
        _customerSession.SetupGet(s => s.AccessToken).Returns((string?)null);

        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto>().AsReadOnly());

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object,
            _cartState.Object, _customerSession.Object, _addressService.Object,
            configuration: new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Accounts:BaseUrl"] = "http://accounts.test/" })
                .Build());
    }

    [Fact]
    public void RevealCheckoutForm_FocusesCustomerNameInput()
    {
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        ClickCheckoutButton(cut);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-customer-name']")));

        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public void RevealCheckoutForm_InvokesScrollIntoViewInterop()
    {
        // spec-customer-checkout-042 ("Form revealed on mobile viewport"): the
        // reveal scrolls the form into view through the full page flow (tap
        // "Finalizar compra" → form mounts). The smooth vs reduced-motion choice
        // lives in the JS helper and is verified by the visual smoke.
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        ClickCheckoutButton(cut);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-customer-name']")));

        var scroll = JSInterop.VerifyInvoke("window.scrollReveal.intoView");
        Assert.Single(scroll.Arguments);
        Assert.IsType<ElementReference>(scroll.Arguments[0]);
    }
}
