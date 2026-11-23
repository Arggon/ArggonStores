using ArggonStores.Shared.Cart;
using ArggonStores.Web.Components.UI;
using Bunit;

namespace ArggonStores.Web.Tests.Components;
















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


    private static AngleSharp.Dom.IElement MiddleCell(IRenderedComponent<QuantityStepper> cut)
        => cut.Find("div > div");

    [Fact]
    public void Stepper_MiddleCell_CanShrinkBelowItsContent()
    {
        var cell = MiddleCell(RenderStepper());

        Assert.Contains("min-w-0", cell.ClassName);
    }

    [Fact]
    public void Stepper_Input_YieldsWidthDownToTheWrapped6chFloor_AndNotToZero()
    {











        var input = RenderStepper().Find("#layout-stepper-input");

        var classes = input.ClassName;






        Assert.Contains("min-w-[calc(6ch+1rem)]", classes);
        Assert.Contains("@[10rem]:min-w-11", classes);
        Assert.Contains("w-20", classes);
        Assert.DoesNotContain("min-w-0", classes);
    }

    [Fact]
    public void Stepper_UnitLabel_IsNotTheOneThatGivesUpWidth()
    {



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

            Assert.Contains("w-[48px]", classes);
            Assert.Contains("h-[48px]", classes);
            Assert.Contains("shrink-0", classes);
        }
    }

    [Fact]
    public void Stepper_Root_KeepsItsWidthContract()
    {



        var root = RenderStepper().Find("div").ClassName;

        Assert.Contains("w-full", root);
        Assert.Contains("max-w-[240px]", root);
        Assert.Contains("mx-auto", root);
    }

    [Fact]
    public void Stepper_UnitLabel_WrapsBelowTheQuantityInsteadOfOverlappingPlus()
    {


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





        var cut = RenderStepper();
        var root = cut.Find("div").ClassName;
        var cell = MiddleCell(cut).ClassName;

        Assert.Contains("@container", root);
        Assert.Contains("flex-wrap", root);
        Assert.Contains("order-first", cell);
        Assert.Contains("basis-full", cell);
        Assert.Contains("@[10rem]:order-none", cell);
        Assert.Contains("@[10rem]:basis-0", cell);
    }

    [Fact]
    public void Stepper_WideValueFloor_DoesNotApplyInTheOneRowLayout()
    {



        var cut = RenderStepper();
        var input = cut.Find("#layout-stepper-input").ClassName;
        var cell = MiddleCell(cut).ClassName;

        Assert.DoesNotContain("@[12rem]", input + " " + cell);
        Assert.Contains("@[10rem]:min-w-11", input);
        Assert.Contains("@[10rem]:basis-0", cell);
    }
}
