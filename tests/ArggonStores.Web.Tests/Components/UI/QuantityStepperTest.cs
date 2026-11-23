using System.Globalization;

using ArggonStores.Shared.Cart;

using AngleSharp.Dom;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Components;

public class QuantityStepperTest : BunitContext
{
    private IRenderedComponent<QuantityStepper> RenderStepper(
        decimal value = 0m,
        decimal step = CartItem.MinWeightQuantity,
        decimal min = 0m,
        decimal max = 100m,
        string? unit = null,
        string? unitType = null,
        Action<decimal>? onValueChanged = null,
        Action? onEnter = null,
        bool selectOnFocus = false)
    {
        return Render<QuantityStepper>(p =>
        {
            p.Add(c => c.Value, value);
            p.Add(c => c.Step, step);
            p.Add(c => c.Min, min);
            p.Add(c => c.Max, max);
            p.Add(c => c.Unit, unit);
            p.Add(c => c.UnitType, unitType);
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.SelectOnFocus, selectOnFocus);
            p.Add(c => c.ValueChanged, EventCallback.Factory.Create<decimal>(this, d => onValueChanged?.Invoke(d)));
            p.Add(c => c.OnEnter, EventCallback.Factory.Create(this, () => onEnter?.Invoke()));
        });
    }

    private static IElement IncrementButton(IRenderedComponent<QuantityStepper> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Trim() == "add");

    private static IElement DecrementButton(IRenderedComponent<QuantityStepper> cut) =>
        cut.FindAll("button").First(b => b.TextContent.Trim() == "remove");

    private static IElement Input(IRenderedComponent<QuantityStepper> cut) =>
        cut.Find("#quantity-stepper-input");

    [Fact]
    public void Increment_RoundsToTwoDecimals_AndRaisesValueChanged()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1.45m, step: 0.1m, onValueChanged: d => raised = d);

        IncrementButton(cut).Click();

        Assert.Equal(1.55m, raised);
        Assert.Equal("1.55", Input(cut).GetAttribute("value"));
    }

    [Fact]
    public void Increment_AtMax_IsDisabledAndNoOp()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 5m, max: 5m, onValueChanged: d => raised = d);

        var button = IncrementButton(cut);
        Assert.NotNull(button.GetAttribute("disabled"));

        button.Click();

        Assert.Null(raised);
        Assert.Equal("5.0", Input(cut).GetAttribute("value"));
    }

    [Fact]
    public void Decrement_BelowMin_ClampsAtMin()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 0.005m, min: 0m, onValueChanged: d => raised = d);

        DecrementButton(cut).Click();

        Assert.Equal(0m, raised);
        Assert.Equal("0.0", Input(cut).GetAttribute("value"));
        Assert.NotNull(DecrementButton(cut).GetAttribute("disabled"));
    }

    [Fact]
    public void TypingIsNotReformatted_WhileFocused_AndCommitsOnBlur()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1m, onValueChanged: d => raised = d);

        Input(cut).Input("15");


        Assert.Contains("value=\"15\"", cut.Markup);
        Assert.Null(raised);

        Input(cut).Blur();

        Assert.Equal(15m, raised);
        Assert.Contains("value=\"15.0\"", cut.Markup);
    }

    [Fact]
    public void Enter_CommitsValue()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1m, onValueChanged: d => raised = d);

        Input(cut).Input("2.5");
        Input(cut).KeyDown("Enter");

        Assert.Equal(2.5m, raised);
    }



    [Fact]
    public void Enter_RaisesOnEnter_AfterCommit()
    {
        decimal? raised = null;
        decimal? raisedAtEnter = null;
        var cut = RenderStepper(value: 1m, onValueChanged: d => raised = d, onEnter: () => raisedAtEnter = raised);

        Input(cut).Input("3");
        Input(cut).KeyDown("Enter");

        Assert.Equal(3m, raised);
        Assert.Equal(3m, raisedAtEnter);
    }

    [Fact]
    public void Enter_RaisesOnEnter_EvenWhenCommitIsNoOp()
    {
        decimal? raised = null;
        var onEnterCount = 0;
        var cut = RenderStepper(value: 1m, onValueChanged: d => raised = d, onEnter: () => onEnterCount++);




        Input(cut).Input("");
        Input(cut).KeyDown("Enter");

        Assert.Null(raised);
        Assert.Equal(1, onEnterCount);
        Assert.Contains("value=\"1.0\"", cut.Markup);
    }

    [Fact]
    public void InvalidInput_DoesNotRaiseValueChanged()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1m, onValueChanged: d => raised = d);

        Input(cut).Input("");
        Input(cut).Blur();

        Assert.Null(raised);

        Assert.Contains("value=\"1.0\"", cut.Markup);
    }





    [Fact]
    public void Focus_WithSelectOnFocus_InvokesSelectInterop()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = RenderStepper(value: 5m, selectOnFocus: true);

        Input(cut).Focus();

        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "selectText");
    }

    [Fact]
    public void Focus_ByDefault_DoesNotInvokeSelectInterop()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = RenderStepper(value: 5m);

        Input(cut).Focus();

        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "selectText");
    }

    [Fact]
    public void Parse_IsCultureIndependent_InCommaDecimalLocale()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {

            var culture = (CultureInfo)CultureInfo.GetCultureInfo("es-AR").Clone();
            CultureInfo.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;

            decimal? raised = null;
            var cut = RenderStepper(value: 0m, onValueChanged: d => raised = d);


            Input(cut).Input("1.5");
            Input(cut).Blur();

            Assert.Equal(1.5m, raised);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.DefaultThreadCurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void CommaGroupedText_IsRejected_NeverParsedAsThousands()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 2m, onValueChanged: d => raised = d);




        Input(cut).Input("1,5");
        Input(cut).Blur();

        Assert.Null(raised);
        Assert.Contains("value=\"2.0\"", cut.Markup);
    }

    [Fact]
    public void UnitLabel_IsRendered()
    {
        var cut = RenderStepper(unit: "kg");

        Assert.Contains("kg", cut.Markup);
    }




    [Fact]
    public void UnitType_Unit_RendersWholeNumbers_NeverForcedDecimal()
    {
        decimal? raised = null;
        var cut = RenderStepper(
            value: 2m,
            step: CartItem.UnitQuantityStep,
            unit: "und",
            unitType: CartItem.UnitTypeUnit,
            onValueChanged: d => raised = d);


        Assert.Equal("2", Input(cut).GetAttribute("value"));

        IncrementButton(cut).Click();

        Assert.Equal(3m, raised);
        Assert.Equal("3", Input(cut).GetAttribute("value"));
    }

    [Fact]
    public void UnitType_Unit_TypedFraction_SnapsAndDisplaysWholeNumber()
    {
        decimal? raised = null;
        var cut = RenderStepper(
            value: 2m,
            step: CartItem.UnitQuantityStep,
            unitType: CartItem.UnitTypeUnit,
            onValueChanged: d => raised = d);

        Input(cut).Input("2.5");
        Input(cut).Blur();

        Assert.Equal(3m, raised);
        Assert.Equal("3", Input(cut).GetAttribute("value"));
    }

    [Fact]
    public void UnitType_Weight_RendersDecimals()
    {
        var cut = RenderStepper(
            value: 1.37m,
            unit: "kg",
            unitType: CartItem.UnitTypeWeight);


        Assert.Equal("1.37", Input(cut).GetAttribute("value"));
    }

    [Fact]
    public void UnitType_Weight_WholeKilos_KeepTrailingDecimalDigit()
    {
        var cut = RenderStepper(
            value: 1m,
            unitType: CartItem.UnitTypeWeight);


        Assert.Equal("1.0", Input(cut).GetAttribute("value"));
    }

    [Fact]
    public void InputCommit_AboveMax_Clamps()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1m, max: 5m, onValueChanged: d => raised = d);

        Input(cut).Input("9");
        Input(cut).Blur();

        Assert.Equal(5m, raised);
        Assert.Contains("value=\"5.0\"", cut.Markup);
    }

    [Fact]
    public void TypedTwoDecimalWeight_IsAcceptedUnchanged_OnCommit()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1m, step: CartItem.MinWeightQuantity, onValueChanged: d => raised = d);

        Input(cut).Input("1.75");
        Input(cut).Blur();


        Assert.Equal(1.75m, raised);
        Assert.Contains("value=\"1.75\"", cut.Markup);
    }

    [Fact]
    public void TypedOffGridWeight_SnapsToCanonicalGrid_OnCommit()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 1m, step: CartItem.MinWeightQuantity, onValueChanged: d => raised = d);

        Input(cut).Input("1.555");
        Input(cut).Blur();


        Assert.Equal(1.56m, raised);
        Assert.Contains("value=\"1.56\"", cut.Markup);
    }

    [Fact]
    public void TypedOffStepUnit_SnapsToWholeUnit_OnCommit()
    {
        decimal? raised = null;
        var cut = RenderStepper(value: 2m, step: CartItem.UnitQuantityStep, onValueChanged: d => raised = d);

        Input(cut).Input("2.5");
        Input(cut).KeyDown("Enter");


        Assert.Equal(3m, raised);
    }

    [Fact]
    public void DefaultStep_IsSharedMinWeightQuantity()
    {
        decimal? raised = null;
        var cut = Render<QuantityStepper>(p =>
        {
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.ValueChanged, EventCallback.Factory.Create<decimal>(this, d => raised = d));
        });

        Input(cut).Input("0.005");
        Input(cut).Blur();

        Assert.Equal(0.01m, raised);
    }



    [Fact]
    public void Splat_WithAllowedAttributes_SplatsThemOntoWrapperDiv()
    {
        var cut = Render<QuantityStepper>(p =>
        {
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.AdditionalAttributes, new Dictionary<string, object>
            {
                ["data-testid"] = "cart-stepper",
                ["aria-label"] = "Quantity",
                ["title"] = "Quantity",
            });
        });

        var wrapper = cut.Find("div.flex");
        Assert.Equal("cart-stepper", wrapper.GetAttribute("data-testid"));
        Assert.Equal("Quantity", wrapper.GetAttribute("aria-label"));
    }

#if DEBUG
    [Fact]
    public void Splat_WithOnChange_ThrowsInDebug()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Render<QuantityStepper>(p =>
        {
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.AdditionalAttributes, new Dictionary<string, object> { ["onchange"] = "evil()" });
        }));

        Assert.Contains("onchange", exception.Message);
    }

    [Fact]
    public void Splat_WithMixedCasingOnAttribute_ThrowsNamingOffender()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Render<QuantityStepper>(p =>
        {
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.AdditionalAttributes, new Dictionary<string, object> { ["ONINPUT"] = "evil()" });
        }));

        Assert.Contains("ONINPUT", exception.Message);
    }
#else
    [Fact]
    public void Splat_WithOnAttribute_DropsItAndKeepsAllowed()
    {
        var cut = Render<QuantityStepper>(p =>
        {
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.AdditionalAttributes, new Dictionary<string, object>
            {
                ["onchange"] = "evil()",
                ["ONINPUT"] = "evil()",
                ["data-testid"] = "cart-stepper",
            });
        });

        var wrapper = cut.Find("div.flex");
        Assert.False(wrapper.HasAttribute("onchange"));
        Assert.False(wrapper.HasAttribute("ONINPUT"));
        Assert.Equal("cart-stepper", wrapper.GetAttribute("data-testid"));
    }
#endif

    [Fact]
    public void Splat_WithClassAttribute_MergesCaseInsensitivelyIntoWrapperClasses()
    {
        var cut = Render<QuantityStepper>(p =>
        {
            p.Add(c => c.InputId, "quantity-stepper-input");
            p.Add(c => c.AdditionalAttributes, new Dictionary<string, object> { ["Class"] = "max-w-none" });
        });

        var classAttribute = cut.Find("div.flex").GetAttribute("class");

        Assert.NotNull(classAttribute);
        Assert.Contains("rounded-xl", classAttribute);
        Assert.Contains("max-w-none", classAttribute);
    }
}
