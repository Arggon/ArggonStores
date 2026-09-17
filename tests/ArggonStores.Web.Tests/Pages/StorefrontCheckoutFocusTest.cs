using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Checkout-form focus behavior on the storefront (openspec fix-storefront-checkout-scroll-focus,
/// task 3.1): revealing the checkout form must invoke FocusAsync on the customer name field.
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
        _customerSession.SetupGet(s => s.IsAuthenticated).Returns(false);
        _customerSession.SetupGet(s => s.Customer).Returns((CustomerDto?)null);
        _customerSession.SetupGet(s => s.AccessToken).Returns((string?)null);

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
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Accounts:BaseUrl"] = "http://accounts.test/" })
            .Build());
    }

    [Fact]
    public void RevealCheckoutForm_FocusesCustomerNameInput()
    {
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Finalizar Compra")).Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-customer-name']")));

        JSInterop.VerifyFocusAsyncInvoke();
    }
}
