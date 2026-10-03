using Microsoft.Extensions.DependencyInjection;
using Moq;

using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for task-pos-input-edge-polish (I5): after a committed edit
/// of a POS cart line's quantity, the input must reflect the value the cart holds —
/// in particular after the state clamps a typed quantity at the stock cap, the raw
/// out-of-range text may not survive in the field.
/// </summary>
/// <remarks>
/// <para>
/// The browser-side failure mechanism is Blazor's diff, not the clamp: the input
/// renders <c>value="@GetDisplayValue(item)"</c>, and the at-cap clamp lands on the
/// quantity the line already had (typing 99 over a line at its 5-unit cap commits 5
/// again), so the rendered string is unchanged and a real browser never rewrites
/// the DOM input — the raw "99" survives while the cart holds 5. The fix replaces
/// the input element on those commits via a per-line display-reset generation
/// (<c>@key</c>, mirrored in the <c>data-qty-reset</c> attribute). bUnit re-applies
/// input values on every re-render, so it cannot reproduce the leftover directly:
/// these tests pin both the value contract AND the reset generation — bumped on the
/// paths that need it (clamp, cleared-field no-op), untouched on the paths that
/// don't (a plainly changed value, the parse rejection whose raw text is kept on
/// purpose behind the inline role="alert").
/// </para>
/// <para>
/// The mock reproduces PosCartState.UpdateQuantityCoreAsync's clamp-then-notify
/// contract (mutate the line, raise OnChange) on the real <see cref="Cart"/>.
/// </para>
/// </remarks>
public class PosCartQuantityDisplayTest : BunitContext
{
    private (IRenderedComponent<Cart> Cut, Mock<ICartState> State, List<CartItem> Items) RenderCart(
        CartItem item,
        decimal stockCap)
    {
        var items = new List<CartItem> { item };
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(() => items.AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(stockCap);
        cartState
            .Setup(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()))
            .Callback<int, decimal>((index, qty) =>
            {
                // PosCartState.UpdateQuantityCoreAsync's snap/clamp contract.
                var line = items[index];
                if (line.UnitType == CartItem.UnitTypeWeight)
                {
                    line.Weight = Math.Min(CartItem.SnapToGrid(qty, line.UnitType), stockCap);
                }
                else
                {
                    line.Quantity = (int)Math.Min(qty, stockCap);
                }

                cartState.Raise(x => x.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        Services.AddSingleton(cartState.Object);

        return (Render<Cart>(), cartState, items);
    }

    private static string InputValue(IRenderedComponent<Cart> cut) =>
        cut.Find("input[type='number']").GetAttribute("value") ?? "";

    private static string ResetGeneration(IRenderedComponent<Cart> cut) =>
        cut.Find("input[type='number']").GetAttribute("data-qty-reset") ?? "0";

    // The QA scenario: the line already sits at the stock cap (+/− or a previous
    // commit) and the cashier types a bigger number. The state clamps the commit
    // back to the cap; the display reset fires so a real browser rewrites the field
    // to the clamped value instead of keeping the raw "99".
    [Fact]
    public void ClampCommit_AboveCapOnLineAlreadyAtCap_ResetsInputToClampedValue()
    {
        var (cut, state, items) = RenderCart(MakePosItem(qty: 5, stock: 5m), stockCap: 5m);

        Assert.Equal("5", InputValue(cut));
        Assert.Equal("0", ResetGeneration(cut));

        cut.Find("input[type='number']").Change("99");

        Assert.Equal(5, items[0].Quantity);
        Assert.Multiple(
            () => Assert.Equal("5", InputValue(cut)),
            () => Assert.Equal("1", ResetGeneration(cut)));
        state.Verify(x => x.UpdateQuantity(0, 99m), Times.Once);
    }

    // Control: when the commit changes the value, the rendered string differs and
    // the browser rewrites the input on the plain re-render — no display reset.
    [Fact]
    public void Commit_BelowCap_UpdatesValueWithoutDisplayReset()
    {
        var (cut, _, items) = RenderCart(MakePosItem(qty: 2, stock: 5m), stockCap: 5m);

        cut.Find("input[type='number']").Change("4");

        Assert.Equal(4, items[0].Quantity);
        Assert.Multiple(
            () => Assert.Equal("4", InputValue(cut)),
            () => Assert.Equal("0", ResetGeneration(cut)));
    }

    // Weight lines clamp through the same state path (snap-then-clamp): a typed
    // 9.5 kg over a line already at the 5 kg cap commits 5 kg and gets the same
    // display reset.
    [Fact]
    public void ClampCommit_WeightLineAboveCap_ResetsInputToClampedWeight()
    {
        var (cut, _, items) = RenderCart(
            MakePosItem(unitType: CartItem.UnitTypeWeight, weight: 5m, stock: 5m),
            stockCap: 5m);

        Assert.Equal("5", InputValue(cut));

        cut.Find("input[type='number']").Change("9.5");

        Assert.Equal(5m, items[0].Weight);
        Assert.Multiple(
            () => Assert.Equal("5", InputValue(cut)),
            () => Assert.Equal("1", ResetGeneration(cut)));
    }

    // The cleared-field no-op keeps the last committed quantity (the same contract
    // as the shared QuantityStepper, per the handler's own comment); the display
    // reset makes the field show that value again instead of staying emptied.
    [Fact]
    public void ClearedFieldCommit_KeepsCommittedValue_AndResetsInputToIt()
    {
        var (cut, state, items) = RenderCart(MakePosItem(qty: 5, stock: 5m), stockCap: 5m);

        cut.Find("input[type='number']").Change("");

        Assert.Equal(5, items[0].Quantity);
        Assert.Multiple(
            () => Assert.Equal("5", InputValue(cut)),
            () => Assert.Equal("1", ResetGeneration(cut)));
        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }

    // The parse rejection keeps the raw text on purpose — the inline role="alert"
    // explains it (the acceptance's "explains the rejection inline" branch) — so no
    // display reset fires there.
    [Fact]
    public void ParseRejection_ExplainsInline_WithoutDisplayReset()
    {
        var (cut, state, _) = RenderCart(MakePosItem(qty: 5, stock: 5m), stockCap: 5m);

        cut.Find("input[type='number']").Change("1,5");

        Assert.Multiple(
            () => Assert.Equal("0", ResetGeneration(cut)),
            () => Assert.Equal("true", cut.Find("input[type='number']").GetAttribute("aria-invalid")),
            () => Assert.Single(cut.FindAll("[data-testid='cart-qty-error']")));
        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
    }
}
