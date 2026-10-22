using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Tests.Common;
using Bunit;

using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// The cart line's layout contract against the quantity stepper overflowing onto
/// the line price (<c>bug-storefront-cart-stepper-overlaps-line-price</c>).
/// </summary>
/// <remarks>
/// <para>
/// Measured on the real stack: the stepper's min-content (241px — two 44px touch
/// targets, a 96px input, the unit label and the box padding) exceeded the width
/// the 25rem cart aside gives the column (202px at lg), so the stepper's children
/// spilled out of its own box and the <c>+</c> painted over the price (648px² of
/// box intersection at 1024 and 1280). Below <c>sm</c> the single line is ~97px
/// over budget, which is why the row wraps and the column keeps a basis equal to
/// the stepper's own <c>max-w-[240px]</c> there.
/// </para>
/// <para>
/// bUnit has no layout engine, so these assert the markup contract the geometry
/// depends on; the geometric behavior itself is covered by the browser smoke
/// (see the work item's report). Selectors bind to <c>data-testid</c> and
/// <c>aria-label</c> only — never to copy text or icon glyphs.
/// </para>
/// </remarks>
public class StorefrontCartLinesLayoutTest : BunitContext
{
    private static readonly Guid ProductId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private IRenderedComponent<StorefrontCartLines> RenderLine(decimal quantity = 3m)
    {
        var item = MakeItem(id: ProductId, name: "Semi-Skimmed Milk 2L", price: 3.77m, quantity: quantity, unitType: CartItem.UnitTypeUnit);

        return Render<StorefrontCartLines>(p =>
        {
            p.Add(c => c.Lines, new List<CartItem> { item });
            p.Add(c => c.CurrencySymbol, "$");
        });
    }

    /// <summary>
    /// The row is the stepper column's grandparent: the price is a sibling of the
    /// column, which is why an overflowing stepper reached it.
    /// </summary>
    // Tax kill-switch (task-flag-disable-taxes): with TaxesEnabled off the line
    // price drops its tax term, mirroring the gated
    // StorefrontCartState.GetEffectiveLineAmount.
    [Fact]
    public void CartLine_TaxesDisabled_PriceDropsTaxTerm()
    {
        var item = MakeItem(id: ProductId, name: "Semi-Skimmed Milk 2L", price: 3.77m, quantity: 3m, unitType: CartItem.UnitTypeUnit);

        var cut = Render<StorefrontCartLines>(p =>
        {
            p.Add(c => c.Lines, new List<CartItem> { item });
            p.Add(c => c.CurrencySymbol, "$");
            p.Add(c => c.TaxesEnabled, false);
        });

        // 3.77 * 3 = 11.31 without the 13% IVA term; the tax-inclusive 12.78
        // (the default-on rendering pinned by the layout tests) must not appear.
        Assert.Contains("$11,31", cut.Markup);
        Assert.DoesNotContain("$12,78", cut.Markup);
    }

    private static AngleSharp.Dom.IElement RowOf(IRenderedComponent<StorefrontCartLines> cut)
        => cut.Find($"[data-testid='cart-line-{ProductId}'] > div");

    [Fact]
    public void CartLine_RowWraps_SoTheStepperCanTakeAFullLineOnANarrowAside()
    {
        var row = RowOf(RenderLine());

        var classes = row.ClassName;

        Assert.Contains("flex-wrap", classes);
        Assert.Contains("items-center", classes);
        Assert.Contains("gap-3", classes);
    }

    [Fact]
    public void CartLine_StepperColumn_KeepsTheStepperDesignWidthBelowSm_AndKeepsARemBasisAtSmAndUp()
    {
        // basis-[240px] is the stepper's own max-w: below sm the column refuses to
        // be narrower than the stepper's designed width, which is what pushes the
        // price and the remove control onto the second line instead of letting the
        // stepper spill out of the column. From sm up the basis is 8rem, not 0: at
        // 100% font the row stays single-line (128px fits beside the price), at 200%
        // the 256px basis wraps the price/remove below the name instead of squeezing
        // the name to one character per line (Designer P1 on #714 round 6).
        var column = RowOf(RenderLine()).FirstElementChild!.NextElementSibling!;

        var classes = column.ClassName;

        Assert.Contains("grow", classes);
        Assert.Contains("min-w-0", classes);
        Assert.Contains("basis-[240px]", classes);
        Assert.Contains("sm:basis-[8rem]", classes);
        Assert.DoesNotContain("sm:basis-0", classes);
    }

    [Fact]
    public void CartLine_StepperColumn_DoesNotUseTheFlexShorthand_ThatWouldOverrideTheBasis()
    {
        // `flex-1` is `flex: 1 1 0%`, whose basis would fight `basis-[240px]`
        // depending on which rule the generated bundle emits last. `grow` only sets
        // flex-grow, so the explicit basis always wins.
        var column = RowOf(RenderLine()).FirstElementChild!.NextElementSibling!;

        Assert.DoesNotContain("flex-1", column.ClassName);
    }

    [Fact]
    public void CartLine_Price_IsNeverShrunkOrWrapped()
    {
        // The line price is the information the line exists to convey: it wins over
        // the stepper for width, and a money amount never breaks across lines.
        var price = RowOf(RenderLine()).FirstElementChild!.NextElementSibling!
            .NextElementSibling!;

        Assert.Equal("SPAN", price.TagName);
        Assert.Contains("shrink-0", price.ClassName);
        Assert.Contains("whitespace-nowrap", price.ClassName);
    }

    [Fact]
    public void CartLine_Price_RemainsASiblingOfTheStepperColumn_NotOfTheStepper()
    {
        // The DOM relationship the defect depended on: overflow is only visible to
        // the stepper's siblings, so the price must stay in the row, next to the
        // column that owns the stepper.
        var row = RowOf(RenderLine());
        var children = row.Children.Select(c => c.TagName).ToArray();

        Assert.Equal(["SPAN", "DIV", "SPAN", "BUTTON"], children);
        Assert.Contains("min-w-0", children[1] == "DIV" ? row.Children[1].ClassName : string.Empty);
    }

    [Fact]
    public void CartLine_RendersTheStepperWithItsStableTestHooks()
    {
        var cut = RenderLine();

        // The row, the quantity input and the remove control keep the hooks the
        // rest of the suite (and the E2E suite) selects on.
        Assert.NotNull(cut.Find($"[data-testid='cart-line-{ProductId}']"));
        Assert.NotNull(cut.Find($"#cart-qty-{ProductId}"));
        Assert.NotNull(cut.Find($"[data-testid='cart-remove-{ProductId}']"));
    }

    [Fact]
    public void CartLine_StepperButtons_KeepTheirAccessibleNames()
    {
        var cut = RenderLine();

        Assert.NotNull(cut.Find("button[aria-label='Disminuir cantidad']"));
        Assert.NotNull(cut.Find("button[aria-label='Aumentar cantidad']"));
        Assert.NotNull(cut.Find($"button[aria-label='Eliminar Semi-Skimmed Milk 2L']"));
    }
}
