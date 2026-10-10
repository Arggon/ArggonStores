using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Sticky cart-aside column contract on lg (spec-customer-checkout-042 reveal
/// scroll): the pinned column must be its own scroll container
/// (<c>lg:max-h-[calc(100vh-3rem)]</c> + <c>lg:overflow-y-auto</c>). When the
/// revealed checkout form makes the column taller than the viewport, the
/// document can no longer move the form (the column is pinned by
/// <c>lg:sticky</c>), so the reveal's <c>scrollIntoView</c> relies on this
/// internal scroller. bUnit has no layout engine, so the assertion is the
/// markup contract; the geometric behavior is covered by the 1280x620 visual
/// smoke on the PR.
/// </summary>
public class StorefrontCartAsideStickyColumnTest : BunitContext
{
    [Fact]
    public void Aside_CarriesLgStickyAndInternalScrollClasses()
    {
        var cartState = new Mock<IStorefrontCartState>();
        cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        cartState.Setup(c => c.AreTaxesEnabled).Returns(true); cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        Services.AddSingleton(cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());

        var cut = Render<StorefrontCartAside>(p =>
        {
            p.Add(c => c.CurrencySymbol, "$");
            p.Add(c => c.TimeProvider, new FakeTimeProvider());
        });

        var classes = cut.Find("aside").GetAttribute("class");

        Assert.Contains("lg:sticky", classes);
        Assert.Contains("lg:max-h-[calc(100vh-3rem)]", classes);
        Assert.Contains("lg:overflow-y-auto", classes);
    }
}
