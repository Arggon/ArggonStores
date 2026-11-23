using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Components;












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
