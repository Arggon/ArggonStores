using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Customer-session behavior on the storefront (openspec add-customer-checkout-profile,
/// tasks 2.1/2.2/2.4): session detection, profile pre-fill, accounts-host links, and the
/// post-login cart re-sync.
/// </summary>
public class StorefrontCustomerSessionTest : BunitContext
{
    private const string Subdomain = "mi-tienda";
    private const string AccountsBaseUrl = "http://accounts.test/";

    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();
    private readonly Mock<IAddressService> _addressService = new();

    public StorefrontCustomerSessionTest()
    {
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddSingleton(TimeProvider.System);

        JSInterop.Mode = JSRuntimeMode.Loose;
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

        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto>().AsReadOnly());

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_customerSession.Object);
        Services.AddSingleton(_addressService.Object);
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Accounts:BaseUrl"] = AccountsBaseUrl })
            .Build());
    }

    private void SetupAuthenticated(string accountsBaseUrl = AccountsBaseUrl)
    {
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);
        _customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe",
            Phone = "+51 999 888 777"
        });
        _customerSession.SetupGet(s => s.AccessToken).Returns("customer-access-token");

    }

    private void SetupGuest()
    {
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);
        _customerSession.SetupGet(s => s.Customer).Returns((CustomerDto?)null);
        _customerSession.SetupGet(s => s.AccessToken).Returns((string?)null);
    }

    private IRenderedComponent<Storefront> RenderStorefront()
    {
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        return cut;
    }

    private void OpenCheckout(IRenderedComponent<Storefront> cut)
    {
        cut.FindAll("button").First(b => b.TextContent.Contains("Finalizar Compra")).Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[data-testid='checkout-confirm']")));
    }

    [Fact]
    public void Authenticated_RendersGreetingAndAccountLinks_WhenAccountsHostConfigured()
    {
        SetupAuthenticated();
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='customer-session']")));
        Assert.Contains("Jane", cut.Markup);
        Assert.Contains($"{AccountsBaseUrl.TrimEnd('/')}/profile", cut.Find("[data-testid='account-profile-link']").GetAttribute("href"));
        Assert.Contains($"{AccountsBaseUrl.TrimEnd('/')}/orders", cut.Find("[data-testid='account-orders-link']").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid='customer-guest']"));
    }

    [Fact]
    public void Authenticated_HidesAccountLinks_WhenAccountsHostNotConfigured()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        SetupAuthenticated(accountsBaseUrl: "");
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='customer-session']")));
        Assert.Empty(cut.FindAll("[data-testid='account-profile-link']"));
        Assert.Empty(cut.FindAll("[data-testid='account-orders-link']"));
    }

    [Fact]
    public void Guest_RendersGuestState_WithoutSavedData()
    {
        SetupGuest();
        var cut = RenderStorefront();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='customer-guest']")));
        Assert.Empty(cut.FindAll("[data-testid='customer-session']"));

        OpenCheckout(cut);
        // Guest checkout: no saved data offered, no address selector.
        Assert.Equal(string.Empty, cut.Find("[data-testid='checkout-customer-name']").GetAttribute("value"));
        Assert.Empty(cut.FindAll("[data-testid='address-selector']"));
    }

    [Fact]
    public void Authenticated_PrefillsCheckoutFromProfile()
    {
        SetupAuthenticated();
        var cut = RenderStorefront();
        OpenCheckout(cut);

        Assert.Equal("Jane Doe", cut.Find("[data-testid='checkout-customer-name']").GetAttribute("value"));
        Assert.Equal("jane@test.com", cut.Find("[data-testid='checkout-customer-email']").GetAttribute("value"));
        Assert.Equal("+51 999 888 777", cut.Find("[data-testid='checkout-customer-phone']").GetAttribute("value"));
        Assert.NotNull(cut.Find("[data-testid='address-selector']"));
    }

    [Fact]
    public void Authenticated_PassesCartCustomerToken_OnInit()
    {
        SetupAuthenticated();
        RenderStorefront();

        _cartState.Verify(c => c.SetCustomerToken("customer-access-token"), Times.Once);
    }

    [Fact]
    public void Authenticated_RaisesSessionChange_SyncsCartWithCustomerContext()
    {
        // Simulates a login happening while the storefront is open (design D3): the cart
        // sync must re-run so the server cart gets stamped with the customer id.
        SetupGuest();
        var cut = RenderStorefront();

        SetupAuthenticated();
        _customerSession.Raise(s => s.OnChange += null);

        _cartState.Verify(c => c.SetCustomerToken("customer-access-token"), Times.Once);
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Once);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='customer-session']")));
    }

    [Fact]
    public void Guest_DoesNotSyncCart()
    {
        SetupGuest();
        RenderStorefront();

        _cartState.Verify(c => c.SetCustomerToken(It.IsAny<string?>()), Times.Never);
        _cartState.Verify(c => c.SyncCartWithServer(), Times.Never);
    }

    [Fact]
    public void SelectingSavedAddress_FillsShippingFields()
    {
        SetupAuthenticated();
        _addressService
            .Setup(s => s.GetAddressesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CustomerAddressDto>
            {
                new() { Id = Guid.NewGuid(), Label = "Casa", Line1 = "Av Siempre Viva 123", City = "Lima", StateOrProvince = "Lima", PostalCode = "15001", IsDefault = false }
            }.AsReadOnly());

        var cut = RenderStorefront();
        OpenCheckout(cut);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='address-selector']")));

        cut.WaitForAssertion(() =>
            Assert.Equal("Av Siempre Viva 123", cut.Find("[data-testid='checkout-shipping-line1']").GetAttribute("value")));
        Assert.Equal("Lima", cut.Find("[data-testid='checkout-shipping-city']").GetAttribute("value"));
        Assert.Equal("Lima", cut.Find("[data-testid='checkout-shipping-state']").GetAttribute("value"));
        Assert.Equal("15001", cut.Find("[data-testid='checkout-shipping-postal']").GetAttribute("value"));
    }
}
