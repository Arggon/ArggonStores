using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// POS cart live-region announcements (task-pos-cart-live-regions): the cart view
/// reuses the storefront announcer — <see cref="StorefrontCartLiveRegion"/> markup
/// and the shared <see cref="CartLiveRegionAnnouncer"/> copy via
/// <see cref="PosCartLiveRegionAnnouncer"/> — so mutations (add/remove/quantity/
/// total) are announced politely and the stock-cap clamp rejection assertively.
/// The diff runs on the component's OnChange handler, so these tests drive the
/// same seam the production mutations use: re-seed the mocked <see cref="ICartState"/>
/// and raise OnChange on the renderer's dispatcher (the state container raises it
/// on the sync context in production). The invalid typed-quantity rejection keeps
/// its inline role="alert" as its single announcer — the live-region alert span
/// must stay empty for it (no duplicate announcements).
/// </summary>
public class CartLiveRegionTest : BunitContext
{
    private readonly Mock<ICartState> _cartState = new();

    private static CartItem UnitItem(Guid? id = null, decimal price = 3.99m, decimal qty = 1m, decimal stock = 150m)
        => MakePosItem(id: id, price: price, qty: qty, stock: stock);

    private IRenderedComponent<Cart> RenderWith(List<CartItem> items, decimal total, decimal? stockCap = null)
    {
        _cartState.SetupGet(x => x.Items).Returns(items.AsReadOnly());
        _cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        _cartState.Setup(x => x.GetTotal()).Returns(total);
        if (stockCap is { } cap)
            _cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(cap);
        Services.AddSingleton(_cartState.Object);
        return Render<Cart>();
    }

    // Simulates the state container notifying a cart transition (the OnChange
    // handler re-diffs against the component's baselines). Must run on the
    // renderer's dispatcher: HandleCartChanged calls StateHasChanged directly.
    private Task TransitionToAsync(IRenderedComponent<Cart> cut, List<CartItem> items, decimal total)
    {
        _cartState.SetupGet(x => x.Items).Returns(items.AsReadOnly());
        _cartState.Setup(x => x.GetTotal()).Returns(total);
        return cut.InvokeAsync(() => _cartState.Raise(x => x.OnChange += null));
    }

    private static string StatusText(IRenderedComponent<Cart> cut)
        => cut.Find("[data-testid='cart-live-region'] span[role='status']").TextContent.Trim();

    private static string AlertText(IRenderedComponent<Cart> cut)
        => cut.Find("[data-testid='cart-live-region'] span[role='alert']").TextContent.Trim();

    [Fact]
    public void LiveRegion_IsPreCreatedEmpty_AndPolite_OnFirstRender()
    {
        var cut = RenderWith(new List<CartItem>(), total: 0m);

        var region = cut.Find("[data-testid='cart-live-region']");
        Assert.Equal("polite", region.GetAttribute("aria-live"));
        Assert.NotNull(region.QuerySelector("span[role='status']"));
        Assert.NotNull(region.QuerySelector("span[role='alert']"));
        Assert.Equal(string.Empty, StatusText(cut));
        Assert.Equal(string.Empty, AlertText(cut));
    }

    [Fact]
    public void MountedCart_DoesNotAnnounceItself()
    {
        // The cart restores from localStorage before the first render (Program.cs
        // awaits InitializeAsync), so the mount state is the announcement baseline:
        // a restored cart must not announce "N artículos" without a user mutation.
        var cut = RenderWith(new List<CartItem> { UnitItem(), UnitItem(id: Guid.NewGuid()) }, total: 7.98m);

        Assert.Equal(string.Empty, StatusText(cut));
        Assert.Equal(string.Empty, AlertText(cut));
    }

    [Fact]
    public async Task AddItem_AnnouncesCartSizeAndTotal_Politely()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem() }, total: 3.99m);

        await TransitionToAsync(
            cut,
            new List<CartItem> { UnitItem(), UnitItem(id: Guid.NewGuid()) },
            total: 7.98m);

        Assert.Equal("Carrito: 2 artículos. Total: $7,98.", StatusText(cut));
        Assert.Equal(string.Empty, AlertText(cut));
    }

    [Fact]
    public async Task RemoveItem_AnnouncesRemovalAndTotal_Politely()
    {
        var cut = RenderWith(
            new List<CartItem> { UnitItem(), UnitItem(id: Guid.NewGuid(), price: 5m) },
            total: 8.99m);

        await TransitionToAsync(cut, new List<CartItem> { UnitItem() }, total: 3.99m);

        Assert.Equal("Artículo eliminado del carrito. Total: $3,99.", StatusText(cut));
    }

    [Fact]
    public async Task EmptyingTheCart_AnnouncesTheEmptyCart()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem() }, total: 3.99m);

        await TransitionToAsync(cut, new List<CartItem>(), total: 0m);

        Assert.Equal("Carrito vacío.", StatusText(cut));
    }

    [Fact]
    public async Task QuantityEdit_SameCountChangedTotal_AnnouncesQuantityUpdated()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem(qty: 1) }, total: 3.99m);

        await TransitionToAsync(cut, new List<CartItem> { UnitItem(qty: 3) }, total: 11.97m);

        Assert.Equal("Cantidad actualizada. Total: $11,97.", StatusText(cut));
    }

    [Fact]
    public async Task NoChangeNotification_KeepsThePriorAnnouncementWithoutRepeatingIt()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem() }, total: 3.99m);
        await TransitionToAsync(cut, new List<CartItem> { UnitItem(), UnitItem(id: Guid.NewGuid()) }, total: 7.98m);
        var priorAnnouncement = StatusText(cut);
        Assert.NotEqual(string.Empty, priorAnnouncement);

        // Selection move / no-op burst: neither count nor total changed, so the
        // prior announcement stays (an empty status means "no new announcement").
        await TransitionToAsync(cut, new List<CartItem> { UnitItem(), UnitItem(id: Guid.NewGuid()) }, total: 7.98m);

        Assert.Equal(priorAnnouncement, StatusText(cut));
    }

    [Fact]
    public void TypedQuantityAboveStockCap_IsAnnouncedAssertively_AndStillForwardsToTheState()
    {
        // The state clamps the committed value (its unchanged contract); the view
        // must not swallow the rejection silently. The raw value still reaches
        // UpdateQuantity — clamping stays the state's job.
        var cut = RenderWith(new List<CartItem> { UnitItem(qty: 1) }, total: 3.99m, stockCap: 5m);

        var input = cut.Find("input[type='number']");
        input.Change("99");

        _cartState.Verify(x => x.UpdateQuantity(0, 99m), Times.Once);
        Assert.Equal("Stock insuficiente: la cantidad se ajustó al máximo disponible.", AlertText(cut));
    }

    [Fact]
    public void TypedQuantityAtOrBelowStockCap_RetiresTheStandingRejection()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem(qty: 1) }, total: 3.99m, stockCap: 5m);
        cut.Find("input[type='number']").Change("99");
        Assert.NotEqual(string.Empty, AlertText(cut));

        cut.Find("input[type='number']").Change("3");

        Assert.Equal(string.Empty, AlertText(cut));
    }

    [Fact]
    public async Task CountChangingMutation_RetiresTheStandingRejection()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem(qty: 1) }, total: 3.99m, stockCap: 5m);
        cut.Find("input[type='number']").Change("99");
        Assert.NotEqual(string.Empty, AlertText(cut));

        // An add elsewhere in the POS (quick-add, scanner, modal) changes the count;
        // the clamp rejection about the edited line is retired with the mutation.
        await TransitionToAsync(
            cut,
            new List<CartItem> { UnitItem(qty: 5), UnitItem(id: Guid.NewGuid()) },
            total: 23.95m);

        Assert.Equal(string.Empty, AlertText(cut));
        Assert.Contains("Carrito: 2 artículos", StatusText(cut));
    }

    [Fact]
    public void InvalidTypedQuantity_IsAnnouncedByItsInlineAlertOnly_NotByTheLiveRegion()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem(qty: 1) }, total: 3.99m, stockCap: 5m);

        cut.Find("input[type='number']").Change("not-a-number");

        // The inline banner keeps its assertive semantics; feeding the same text to
        // the sr-only alert span would announce it twice (storefront banner doctrine).
        var inlineError = cut.Find("[data-testid='cart-qty-error']");
        Assert.Equal("alert", inlineError.GetAttribute("role"));
        Assert.Equal(string.Empty, AlertText(cut));
        _cartState.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public async Task StepperMutation_RetiresTheStandingRejection_AndAnnouncesTheUpdate()
    {
        var cut = RenderWith(new List<CartItem> { UnitItem(qty: 3) }, total: 11.97m, stockCap: 5m);
        cut.Find("input[type='number']").Change("99");
        Assert.NotEqual(string.Empty, AlertText(cut));

        var incrementBtn = cut.FindAll("button").First(b => b.TextContent.Trim() == "+");
        incrementBtn.Click();
        await TransitionToAsync(cut, new List<CartItem> { UnitItem(qty: 4) }, total: 15.96m);

        Assert.Equal(string.Empty, AlertText(cut));
        Assert.Equal("Cantidad actualizada. Total: $15,96.", StatusText(cut));
    }
}
