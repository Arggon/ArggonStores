using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Storefront mobile cart bar (task-mobile-cart-discoverability-at-390): the
/// sticky "Ver carrito" affordance that makes the cart reachable below lg, where
/// the aside renders after the whole grid and the only add-to-cart cue was the
/// transient toast. Presence/absence rules: the bar renders exactly while the
/// cart has lines (appears with the first add via the cart state container — no
/// add-event wiring), hides again when the cart empties, and its markup carries
/// the sticky + lg:hidden contract. The action: "Ver carrito" scrolls to and
/// focuses the cart aside through <c>window.scrollReveal.toCartAside</c> with
/// the aside's element id.
/// </summary>
public class StorefrontMobileCartBarTest : BunitContext
{
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly List<CartItem> _items = new();

    public StorefrontMobileCartBarTest()
    {
        _cartState.Setup(c => c.Items).Returns(() => _items.AsReadOnly());
        _cartState.Setup(c => c.GetTotal()).Returns(() => _items.Sum(i => i.UnitPrice * i.Quantity));
        Services.AddSingleton(_cartState.Object);
        // Strict: the bar touches JS only through the "Ver carrito" action, so
        // the exact invocation below is assertable without Loose-mode noise.
        JSInterop.Mode = JSRuntimeMode.Strict;
    }

    private CartItem MakeLine(string name = "Pan", decimal price = 10m) => new()
    {
        ProductId = Guid.NewGuid(),
        ProductName = name,
        UnitPrice = price,
        TaxRate = 0m,
        Quantity = 1,
        UnitType = CartItem.UnitTypeUnit,
    };

    private IRenderedComponent<StorefrontMobileCartBar> RenderBar(string? currency = "$") =>
        Render<StorefrontMobileCartBar>(p => p.Add(c => c.CurrencySymbol, currency));

    // ── presence rules ──

    [Fact]
    public void Bar_IsNotRendered_WhenCartIsEmpty()
    {
        var cut = RenderBar();

        Assert.Empty(cut.FindAll("[data-testid='storefront-mobile-cart-bar']"));
    }

    [Fact]
    public void Bar_AppearsWithCountAndTotal_WhenCartHasItems()
    {
        _items.Add(MakeLine(price: 10m));
        _items.Add(MakeLine(name: "Leche", price: 2.5m));

        var cut = RenderBar();

        var bar = cut.Find("[data-testid='storefront-mobile-cart-bar']");
        Assert.Contains("2 artículos", bar.QuerySelector("[data-testid='storefront-mobile-cart-bar-count']")!.TextContent);
        Assert.Contains("$12.50", bar.QuerySelector("[data-testid='storefront-mobile-cart-bar-total']")!.TextContent);
    }

    [Fact]
    public void Bar_AppearsOnFirstAdd_ThroughTheContainerSubscription()
    {
        var cut = RenderBar();
        Assert.Empty(cut.FindAll("[data-testid='storefront-mobile-cart-bar']"));

        // The add path lives in the catalog (toast-worker territory); the bar
        // only follows the cart state container, so raising OnChange after the
        // state grew is exactly what a real add does to it.
        _items.Add(MakeLine());
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            Assert.Single(cut.FindAll("[data-testid='storefront-mobile-cart-bar']")));
        Assert.Contains("1 artículo", cut.Find("[data-testid='storefront-mobile-cart-bar-count']").TextContent);
    }

    [Fact]
    public void Bar_Hides_WhenCartEmpties()
    {
        _items.Add(MakeLine());
        var cut = RenderBar();
        Assert.NotNull(cut.Find("[data-testid='storefront-mobile-cart-bar']"));

        _items.Clear();
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            Assert.Empty(cut.FindAll("[data-testid='storefront-mobile-cart-bar']")));
    }

    // ── markup contract (bUnit has no layout engine — same style as
    //    StorefrontCartAsideStickyColumnTest) ──

    [Fact]
    public void Bar_IsSticky_AndMobileOnly()
    {
        _items.Add(MakeLine());

        var classes = RenderBar().Find("[data-testid='storefront-mobile-cart-bar']").GetAttribute("class")!;

        Assert.Contains("sticky", classes);
        Assert.Contains("lg:hidden", classes);
    }

    // ── the action ──

    [Fact]
    public void ViewCart_InvokesScrollRevealToCartAside_WithTheAsideElementId()
    {
        _items.Add(MakeLine());
        var cut = RenderBar();

        cut.Find("[data-testid='storefront-mobile-cart-bar-view']").Click();

        var invocation = JSInterop.VerifyInvoke("window.scrollReveal.toCartAside");
        Assert.Equal(StorefrontMobileCartBar.CartAsideElementId, invocation.Arguments[0]);
    }

    [Fact]
    public void AsideElementId_MatchesTheCartAsideMarkupContract()
    {
        // Guard against drift between the bar's scroll target and the aside
        // element the discoverability integration test pins on the real aside.
        Assert.Equal("storefront-cart", StorefrontMobileCartBar.CartAsideElementId);
    }
}
