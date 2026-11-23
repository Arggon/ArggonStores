using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Tests.Common;
using Bunit;

using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;






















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



        var column = RowOf(RenderLine()).FirstElementChild!.NextElementSibling!;

        Assert.DoesNotContain("flex-1", column.ClassName);
    }

    [Fact]
    public void CartLine_Price_IsNeverShrunkOrWrapped()
    {


        var price = RowOf(RenderLine()).FirstElementChild!.NextElementSibling!
            .NextElementSibling!;

        Assert.Equal("SPAN", price.TagName);
        Assert.Contains("shrink-0", price.ClassName);
        Assert.Contains("whitespace-nowrap", price.ClassName);
    }

    [Fact]
    public void CartLine_Price_RemainsASiblingOfTheStepperColumn_NotOfTheStepper()
    {



        var row = RowOf(RenderLine());
        var children = row.Children.Select(c => c.TagName).ToArray();

        Assert.Equal(["SPAN", "DIV", "SPAN", "BUTTON"], children);
        Assert.Contains("min-w-0", children[1] == "DIV" ? row.Children[1].ClassName : string.Empty);
    }

    [Fact]
    public void CartLine_RendersTheStepperWithItsStableTestHooks()
    {
        var cut = RenderLine();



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
