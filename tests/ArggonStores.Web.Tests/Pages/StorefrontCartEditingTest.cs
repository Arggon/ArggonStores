using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart line editing (OpenSpec storefront-weight-quantity-selection, task 3.2):
/// QuantityStepper per line with weight lines accepting the 0.01 kg grid on typed input
/// and stepping 0.1 on the +/- buttons, unit lines stepping 1, stock clamping via the
/// line's captured Stock, and 0 removing the line
/// (UpdateQuantity with a non-positive quantity removes — StorefrontCartState behavior).
/// </summary>
public class StorefrontCartEditingTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();

    public StorefrontCartEditingTest()
    {
        _cartState = CreateCartState(_trackedItems);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());

        this.RegisterStorefrontServices(cartState: _cartState.Object);
    }

    private IRenderedComponent<Storefront> RenderWithItems(params CartItem[] items)
    {
        _trackedItems.AddRange(items);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains(items[0].ProductName, cut.Markup));
        return cut;
    }

    [Fact]
    public void WeightLine_PlusButton_StepsTenthKilo()
    {
        // The line carries its add-time stock snapshot (3 kg): the editing cap is
        // max(quantity, snapshot), so a 0.1 step from 0.5 stays under the cap.
        var item = MakeItem(quantity: 0.5m, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0.6m), Times.Once));
        cut.WaitForAssertion(() => Assert.Contains("$6.78", cut.Find("aside").TextContent));
        Assert.Equal(0.6m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputEdit_AcceptsTwoDecimals()
    {
        // Typed two-decimal values are on the canonical 0.01 kg grid
        // (CartItem.MinWeightQuantity) and commit unchanged.
        var item = MakeItem(quantity: 0.5m, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"#cart-qty-{item.ProductId}").Input("1.75");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 1.75m), Times.Once));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("1.75", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
            Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
        });
    }

    [Fact]
    public void WeightLine_InputEdit_SnapsBeyondTwoDecimals()
    {
        // Typed off-grid values (3+ decimals) snap onto the canonical 0.01 kg grid so the
        // committed quantity is always one the server accepts.
        var item = MakeItem(quantity: 0.5m, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"#cart-qty-{item.ProductId}").Input("1.555");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 1.56m), Times.Once));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("1.56", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
            Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
        });
    }

    [Fact]
    public void WeightLine_DecrementButton_StepsTenthKilo()
    {
        // Stock 0 (the fixture default) pins the zero-stock cap policy's editability
        // half: the line caps at its current quantity (0.5) but downward edits commit.
        var item = MakeItem(quantity: 0.5m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Disminuir cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 0.4m), Times.Once));
        Assert.Equal(0.4m, _trackedItems.Single(i => i.ProductId == item.ProductId).Quantity);
    }

    [Fact]
    public void WeightLine_InputAboveStock_ClampsToStock()
    {
        // The unchanged stock>0 contract: a normal line (quantity below its snapshot)
        // caps at the snapshot — typing 5 against stock 3 commits 3.
        var item = MakeItem(quantity: 0.5m, stock: 3);
        var cut = RenderWithItems(item);

        Assert.Equal("3", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("max"));

        cut.Find($"#cart-qty-{item.ProductId}").Input("5");
        cut.Find($"#cart-qty-{item.ProductId}").Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    [Fact]
    public void UnitLine_PlusButton_StepsByOne()
    {
        var item = MakeItem(name: "Pan", quantity: 2, unitType: CartItem.UnitTypeUnit, stock: 3m);
        var cut = RenderWithItems(item);

        cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    // ── The zero/over-snapshot cap policy (task-storefront-getcartlinemax-divergence) ──

    // The storefront's editing cap is the POS GetStockCap max() policy: max(current
    // quantity, stock snapshot). A hydrated/restored line for an out-of-stock product
    // (Stock <= 0 — including server-restored lines, which carry no stock) caps at its
    // CURRENT quantity: no growth (the + stepper is disabled, typed entry above the cap
    // clamps back to the current quantity and so never fires), while the line stays
    // editable downward and removable. The previous Stock <= 0 → unbounded cap let such
    // a line grow without bound on the client.
    [Fact]
    public void ZeroStockUnitLine_CapsAtCurrentQuantity_NoGrowth_StillEditable()
    {
        var item = MakeItem(name: "Pan", quantity: 3, unitType: CartItem.UnitTypeUnit, stock: 0);
        var cut = RenderWithItems(item);
        var line = $"div[data-testid='cart-line-{item.ProductId}']";
        var input = cut.Find($"#cart-qty-{item.ProductId}");

        Assert.Equal("3", input.GetAttribute("max"));
        Assert.True(cut.Find($"{line} button[aria-label='Aumentar cantidad']").HasAttribute("disabled"));

        input.Input("5");
        input.Blur();

        // Clamped back to the current quantity is a no-op: the line cannot grow.
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, It.IsAny<decimal>()), Times.Never));
        Assert.Equal("3", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));

        // Still editable downward (the decrement fires an UpdateQuantity) and removable.
        cut.Find($"{line} button[aria-label='Disminuir cantidad']").Click();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 2m), Times.Once));
        Assert.NotNull(cut.Find($"{line} button[data-testid='cart-remove-{item.ProductId}']"));
    }

    [Fact]
    public void ZeroStockWeightLine_CapsAtCurrentQuantity_NoGrowth()
    {
        var item = MakeItem(name: "Queso", quantity: 1.5m, stock: 0);
        var cut = RenderWithItems(item);
        var input = cut.Find($"#cart-qty-{item.ProductId}");

        Assert.Equal("1.5", input.GetAttribute("max"));

        input.Input("2.5");
        input.Blur();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, It.IsAny<decimal>()), Times.Never));
        Assert.Equal("1.5", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
    }

    // POS parity (GetStockCap_UnitItem_QuantityAboveStockSnapshot_ReturnsQuantity): a
    // restored line already above its own snapshot caps at its CURRENT quantity, so a
    // live edit never clamps the displayed quantity down — the old snapshot-only cap
    // silently dropped the over-stock tail when the current quantity was re-typed.
    [Fact]
    public void OverStockLine_CapsAtCurrentQuantity_NeverClampedDown()
    {
        var item = MakeItem(name: "Pan", quantity: 7, unitType: CartItem.UnitTypeUnit, stock: 5m);
        var cut = RenderWithItems(item);
        var input = cut.Find($"#cart-qty-{item.ProductId}");

        Assert.Equal("7", input.GetAttribute("max"));
        Assert.True(cut.Find($"div[data-testid='cart-line-{item.ProductId}'] button[aria-label='Aumentar cantidad']").HasAttribute("disabled"));

        // Re-typing the current quantity commits unchanged — no silent drop to the
        // stale snapshot; anything above is clamped back to the current quantity.
        input.Input("9");
        input.Blur();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, It.IsAny<decimal>()), Times.Never));
        Assert.Equal("7", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));

        // Downward edits still work.
        input.Input("3");
        input.Blur();
        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.UpdateQuantity(item.ProductId, 3m), Times.Once));
    }

    [Fact]
    public void UnitLine_Stepper_ShowsWholeUnits_NotForcedDecimals()
    {
        // Post-#203 regression (task-fix-unit-line-quantity-decimal-format-in-cart-lines):
        // the 2-decimal weight alignment leaked into unit lines, rendering "1.0 und".
        var item = MakeItem(name: "Pan", quantity: 2, unitType: CartItem.UnitTypeUnit);
        var cut = RenderWithItems(item);

        Assert.Equal("2", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value"));
        Assert.Contains("und", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
    }

    [Fact]
    public void WeightLine_Stepper_KeepsDecimalDisplay()
    {
        // Weight lines keep the decimal display the unit-line fix must not flatten.
        var item = MakeItem(quantity: 1.37m);
        var cut = RenderWithItems(item);

        cut.WaitForAssertion(() =>
            Assert.Equal("1.37", cut.Find($"#cart-qty-{item.ProductId}").GetAttribute("value")));
        Assert.Contains("kg", cut.Find($"div[data-testid='cart-line-{item.ProductId}']").TextContent);
    }
}
