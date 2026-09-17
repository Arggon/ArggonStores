using ArggonStores.Web.Pages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Regression test for the checkout payment redirect (OpenSpec refactor-storefront-
/// checkout-extraction, task 1.2): a successful payment preference carrying an
/// <c>init_point</c> must trigger a navigation to that URL when the customer presses
/// "Pagar Ahora". Previously the typed response was boxed as <c>object</c> and the
/// cast discarded the valid <c>init_point</c>, crashing the page.
/// </summary>
public class StorefrontPaymentRedirectTest : BunitContext
{
    private const string Subdomain = "mi-tienda";
    private const string InitPoint = "https://sandbox.mercadopago.com/checkout/v1/redirect?pref-id=test";

    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();

    public StorefrontPaymentRedirectTest()
    {
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddSingleton(TimeProvider.System);

        JSInterop.Mode = JSRuntimeMode.Loose;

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

        _cartState.Setup(c => c.Items).Returns(new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "Manzanas", UnitPrice = 2.5m, TaxRate = 0.13m, Quantity = 1m, UnitType = "Unit" }
        }.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(2.5m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0.33m);
        _cartState.Setup(c => c.GetTotal()).Returns(2.83m);
        _cartState.Setup(c => c.SyncCartWithServer()).Returns(Task.CompletedTask);
        _cartState.SetupGet(c => c.CurrentCartId).Returns(Guid.NewGuid());
        _cartState.Setup(c => c.ClearCart()).Returns(Task.CompletedTask);

        _storefrontService
            .Setup(s => s.CreateOrderAsync(It.IsAny<CreateOrderRequest>(), It.IsAny<string?>()))
            .ReturnsAsync(new EcommerceOrderDto
            {
                Id = Guid.NewGuid(),
                OrderToken = "order-token-123",
                PaymentStatus = "pending",
            });

        // Typed response returned by the mocked service; JSON-level deserialization
        // (snake_case vs camelCase) is covered by the API contract test on
        // StorefrontController, which now returns the typed DTO.
        _storefrontService
            .Setup(s => s.CreatePaymentPreferenceAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentPreferenceResponse
            {
                InitPoint = InitPoint,
                PreferenceId = "pref-123",
                PublicKey = "public-key-123",
            });

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    [Fact]
    public void PayNow_WithValidInitPoint_NavigatesToPreferenceUrl()
    {
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Reveal the inline checkout and fill the required customer fields.
        cut.FindAll("button").First(b => b.TextContent.Contains("Finalizar Compra")).Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='checkout-customer-name']")));
        cut.Find("[data-testid='checkout-customer-name']").Input("Ana Pérez");
        cut.Find("[data-testid='checkout-customer-email']").Input("ana@test.com");
        cut.Find("[data-testid='checkout-shipping-line1']").Input("Calle 1");
        cut.Find("[data-testid='checkout-shipping-city']").Input("Quito");
        cut.Find("[data-testid='checkout-shipping-state']").Input("Pichincha");

        // Confirm the order → confirmation section with the pay-now action.
        cut.Find("[data-testid='checkout-confirm']").Click();
        cut.WaitForAssertion(() => Assert.Contains("Pagar Ahora", cut.Markup));

        // Pressing "Pagar Ahora" must navigate to the preference init_point
        // (force-load, external URL — the regression the smoke test caught).
        cut.FindAll("button").First(b => b.TextContent.Contains("Pagar Ahora")).Click();

        cut.WaitForAssertion(() => Assert.Contains(InitPoint, Nav.Uri));
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();
}
