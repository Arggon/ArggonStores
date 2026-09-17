using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart "Finalizar Compra" button disabled state (OpenSpec
/// remove-storefront-cart-clear-server-cart-id, task 2.1): the aside trigger
/// carries the disabled attribute when the cart is empty and does not when
/// the cart has items.
/// </summary>
public class StorefrontCartCheckoutButtonTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();

    public StorefrontCartCheckoutButtonTest()
    {
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        Services.AddTimeProvider(); // issue #25: shared TimeProvider registration helper

        JSInterop.Mode = JSRuntimeMode.Loose;

        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());

        Services.AddSingleton(Mock.Of<IMarketplaceClientService>());
        Services.AddSingleton(Mock.Of<IStorefrontService>());
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private IRenderedComponent<Storefront> RenderStorefront()
    {
        return Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
    }

    [Fact]
    public void CheckoutButton_Disabled_WhenCartIsEmpty()
    {
        var cut = RenderStorefront();

        cut.WaitForAssertion(() =>
            Assert.Contains("Tu carrito está vacío", cut.Find("aside").TextContent));

        var button = cut.FindAll("aside button")
            .Single(b => b.TextContent.Contains("Finalizar Compra"));
        Assert.True(button.HasAttribute("disabled"));
    }

    [Fact]
    public void CheckoutButton_NotDisabled_WhenCartHasItems()
    {
        var item = MakeItem(name: "Manzanas");
        _trackedItems.Add(item);
        var cut = RenderStorefront();

        cut.WaitForAssertion(() =>
            Assert.Contains(item.ProductName, cut.Markup));

        var button = cut.FindAll("aside button")
            .Single(b => b.TextContent.Contains("Finalizar Compra"));
        Assert.False(button.HasAttribute("disabled"));
    }
}
