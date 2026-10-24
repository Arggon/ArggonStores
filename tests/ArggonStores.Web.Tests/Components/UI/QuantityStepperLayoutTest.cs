using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.UI;
using Bunit;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// The quantity stepper's shrink contract: a flex item's automatic minimum size is
/// its min-content, so without <c>min-w-0</c> the stepper's middle cell refused to
/// shrink below the 96px input plus the unit label. The stepper's min-content
/// (241px) then exceeded its own <c>max-w-[240px]</c> and its children spilled out
/// of the box — the <c>+</c> painted over the cart line's price
/// (<c>bug-storefront-cart-stepper-overlaps-line-price</c>).
/// </summary>
/// <remarks>
/// <para>
/// bUnit has no layout engine, so this asserts the markup contract the geometry
/// depends on; the browser smoke carries the measurements. Selectors bind to
/// <c>aria-label</c> and <c>id</c>, never to copy text or icon glyphs.
/// </para>
/// </remarks>
public class QuantityStepperLayoutTest : BunitContext
{
    private IRenderedComponent<QuantityStepper> RenderStepper(string? unit = "und")
    {
        return Render<QuantityStepper>(p =>
        {
            p.Add(c => c.Value, 3m);
            p.Add(c => c.Unit, unit);
            p.Add(c => c.UnitType, CartItem.UnitTypeUnit);
            p.Add(c => c.InputId, "layout-stepper-input");
        });
    }

    /// <summary>The cell between the two buttons: the one that holds the input and the unit label.</summary>
    private static AngleSharp.Dom.IElement MiddleCell(IRenderedComponent<QuantityStepper> cut)
        => cut.Find("div > div");

    [Fact]
    public void Stepper_MiddleCell_CanShrinkBelowItsContent()
    {
        var cell = MiddleCell(RenderStepper());

        Assert.Contains("min-w-0", cell.ClassName);
    }

    [Fact]
    public void Stepper_Input_YieldsWidthDownToThe44pxFloor_AndNotToZero()
    {
        // The input is what gives up width when the container is narrow. Note the
        // mechanism: a flex item's automatic minimum size is min-content only while
        // min-width is `auto`, so `min-w-11` is what makes the input shrinkable at
        // all — and it floors the result at 44px, keeping the quantity legible.
        // `min-w-0` here would be the opposite of the fix: it would let the input
        // collapse to zero width. w-20 is the preferred width (#715 narrowed it from w-24 so
        // "3 und" still fits on one line at 100% text once the cell can wrap).
        var input = RenderStepper().Find("#layout-stepper-input");

        var classes = input.ClassName;

        // #920: the floor is 6ch of the input's own font, not a px width, so it
        // grows with text size and "12.345" / "999" stay fully visible at 200%.
        Assert.Contains("min-w-[6ch]", classes);
        Assert.DoesNotContain("min-w-11", classes);
        Assert.Contains("w-20", classes);
        Assert.DoesNotContain("min-w-0", classes);
    }

    [Fact]
    public void Stepper_UnitLabel_IsNotTheOneThatGivesUpWidth()
    {
        // The unit label stays legible ("und", "kg") and the input absorbs the
        // deficit instead: truncating the unit would change the meaning of the
        // quantity, while a narrower input only costs comfort.
        var unit = RenderStepper().Find("div > span");

        Assert.DoesNotContain("truncate", unit.ClassName);
        Assert.DoesNotContain("min-w-0", unit.ClassName);
    }

    [Fact]
    public void Stepper_Buttons_KeepTheir44pxTouchTargets()
    {
        var cut = RenderStepper();

        foreach (var label in new[] { "Disminuir cantidad", "Aumentar cantidad" })
        {
            var classes = cut.Find($"button[aria-label='{label}']").ClassName;

            Assert.Contains("min-w-[44px]", classes);
            Assert.Contains("min-h-[44px]", classes);
            // #715: fixed px, not rem, so 200% text doesn't double them to 96px.
            Assert.Contains("w-[48px]", classes);
            Assert.Contains("h-[48px]", classes);
            Assert.Contains("shrink-0", classes);
        }
    }

    [Fact]
    public void Stepper_Root_KeepsItsWidthContract()
    {
        // Unchanged by the fix: the stepper still fills its column up to 240px and
        // centres in it. The defect was the min-content exceeding this cap, not the
        // cap itself.
        var root = RenderStepper().Find("div").ClassName;

        Assert.Contains("w-full", root);
        Assert.Contains("max-w-[240px]", root);
        Assert.Contains("mx-auto", root);
    }

    [Fact]
    public void Stepper_UnitLabel_WrapsBelowTheQuantityInsteadOfOverlappingPlus()
    {
        // #715: at 200% text the unit label ran into the + button. The middle cell
        // wraps and the label never shrinks, so it moves to its own line instead.
        var cut = RenderStepper();
        var cell = MiddleCell(cut);
        var unit = cut.Find("div > div > span");

        Assert.Contains("flex-wrap", cell.ClassName);
        Assert.Contains("shrink-0", unit.ClassName);
        Assert.DoesNotContain("pr-4", unit.ClassName);
    }

    [Fact]
    public void Stepper_ValueCell_TakesItsOwnRowWhenTheStepperIsTooNarrow()
    {
        // #920: when the stepper (a size container) is under 12rem — which at 200%
        // text is always — the value cell spans a full row above −/+ so the
        // stepper grows taller instead of clipping the value. At >=12rem it is
        // back inline between the buttons, keeping the 100% layout.
        var cut = RenderStepper();
        var root = cut.Find("div").ClassName;
        var cell = MiddleCell(cut).ClassName;

        Assert.Contains("@container", root);
        Assert.Contains("flex-wrap", root);
        Assert.Contains("order-first", cell);
        Assert.Contains("basis-full", cell);
        Assert.Contains("@[12rem]:order-none", cell);
        Assert.Contains("@[12rem]:basis-0", cell);
    }
}
