using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Components.UI;








public class InputTest : BunitContext
{
    public InputTest()
    {
        Services.AddSingleton<ILogger<Input>>(NullLogger<Input>.Instance);
    }

    private IRenderedComponent<Input> RenderInput(
        Dictionary<string, object>? additionalAttributes = null,
        EventCallback<KeyboardEventArgs>? onKeyDown = null)
    {
        return Render<Input>(p =>
        {
            p.Add(x => x.Label, "Monto");
            p.Add(x => x.Value, "10");

            if (additionalAttributes is not null)
            {
                p.Add(x => x.AdditionalAttributes, additionalAttributes);
            }

            if (onKeyDown is not null)
            {
                p.Add(x => x.OnKeyDown, onKeyDown.Value);
            }
        });
    }

    [Fact]
    public void Render_WithAllowedAttributes_SplatsThemOntoInput()
    {
        var cut = RenderInput(new Dictionary<string, object>
        {
            ["data-testid"] = "cash-input",
            ["inputmode"] = "decimal",
            ["placeholder"] = "0.00",
            ["aria-label"] = "Cash received",
        });

        var input = cut.Find("input");
        Assert.Equal("cash-input", input.GetAttribute("data-testid"));
        Assert.Equal("decimal", input.GetAttribute("inputmode"));
        Assert.Equal("0.00", input.GetAttribute("placeholder"));
        Assert.Equal("Cash received", input.GetAttribute("aria-label"));
    }

#if DEBUG
    [Fact]
    public void Render_WithOnAttribute_ThrowsInDebug()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => RenderInput(
            new Dictionary<string, object> { ["onfocus"] = "evil()" }));

        Assert.Contains("onfocus", exception.Message);
    }

    [Fact]
    public void Render_WithMixedCasingOnAttributes_ThrowsNamingOffender()
    {


        var upper = Assert.Throws<InvalidOperationException>(() => RenderInput(
            new Dictionary<string, object> { ["ONINPUT"] = "evil()" }));
        Assert.Contains("ONINPUT", upper.Message);

        var pascal = Assert.Throws<InvalidOperationException>(() => RenderInput(
            new Dictionary<string, object> { ["OnKeyDown"] = "evil()" }));
        Assert.Contains("OnKeyDown", pascal.Message);
    }
#else
    [Fact]
    public void Render_WithOnAttribute_DropsItAndKeepsAllowed()
    {
        var cut = RenderInput(new Dictionary<string, object>
        {
            ["onfocus"] = "evil()",
            ["ONINPUT"] = "evil()",
            ["data-testid"] = "cash-input",
        });

        var input = cut.Find("input");
        Assert.False(input.HasAttribute("onfocus"));
        Assert.False(input.HasAttribute("ONINPUT"));
        Assert.Equal("cash-input", input.GetAttribute("data-testid"));
    }
#endif

    [Fact]
    public void Render_WithClassAttribute_MergesCaseInsensitivelyIntoComputedClasses()
    {
        var cut = RenderInput(new Dictionary<string, object> { ["Class"] = "w-32" });

        var classAttribute = cut.Find("input").GetAttribute("class");

        Assert.NotNull(classAttribute);
        Assert.Contains("input-spring", classAttribute);
        Assert.Contains("w-32", classAttribute);
    }

    [Fact]
    public void Render_WithoutAdditionalAttributes_RendersNormal()
    {
        var cut = RenderInput();

        var input = cut.Find("input");
        Assert.Equal("text", input.GetAttribute("type"));
        Assert.Equal("10", input.GetAttribute("value"));
        Assert.False(input.HasAttribute("onfocus"));
    }

    [Fact]
    public void KeyDown_ThroughOnKeyDownParameter_InvokesCallback()
    {
        var keys = new List<string>();

        var cut = RenderInput(onKeyDown: EventCallback.Factory.Create<KeyboardEventArgs>(
            this, e => keys.Add(e.Key)));

        cut.Find("input").KeyDown("Enter");

        Assert.Equal(["Enter"], keys);
    }

    [Fact]
    public void Input_StillRaisesValueChanged_WithSplatPresent()
    {
        string? value = null;
        var cut = Render<Input>(p =>
        {
            p.Add(x => x.Label, "Monto");
            p.Add(x => x.Value, "1");
            p.Add(x => x.AdditionalAttributes, new Dictionary<string, object> { ["inputmode"] = "decimal" });
            p.Add(x => x.ValueChanged, EventCallback.Factory.Create<string>(this, v => value = v));
        });

        cut.Find("input").Input("25");

        Assert.Equal("25", value);
    }

    [Fact]
    public void LabelledInput_RendersTheDomHooksTheFloatingLabelCssKeysOff()
    {





        var cut = RenderInput();

        var input = cut.Find("input");
        Assert.Contains("floating-input", input.ClassName);
        Assert.Equal(" ", input.GetAttribute("placeholder"));

        var label = cut.Find("label");


        Assert.Equal("label", input.NextElementSibling!.LocalName);
        Assert.Contains("Monto", label.TextContent);
    }

    [Fact]
    public void FloatingLabelRule_SingleSourcesFloatViaIndividualTranslateScale_NotTransformShorthand()
    {









        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "Styles", "app.css");
        Assert.True(File.Exists(path), $"Styles/app.css not found at {path}");

        var match = Regex.Match(
            File.ReadAllText(path),
            @"\.floating-input:not\(:placeholder-shown\)\s*\+\s*label[\s\S]*?\{(?<body>[^}]+)\}");

        Assert.True(match.Success,
            "The .floating-input:not(:placeholder-shown) + label rule is missing from Styles/app.css " +
            "(bug-store-details-ui-inconsistencies)");

        var body = match.Groups["body"].Value;
        Assert.Contains("translate: 0 -17px", body);
        Assert.Contains("scale: 0.75", body);
        Assert.DoesNotMatch(@"(^|[;\s])transform\s*:", body);
    }



    [Fact]
    public void Label_IsAssociatedWithInput_ViaForAndId()
    {
        var cut = Render<Input>(p => p.Add(x => x.Label, "Email"));

        var input = cut.Find("input");
        var label = cut.Find("label");
        Assert.False(string.IsNullOrEmpty(input.Id));
        Assert.Equal(input.Id, label.GetAttribute("for"));
    }

    [Fact]
    public void Label_UsesCallerSuppliedId_WhenSplatted()
    {
        var cut = Render<Input>(p => p
            .Add(x => x.Label, "Email")
            .AddUnmatched("id", "customer-email"));

        Assert.Equal("customer-email", cut.Find("input").Id);
        Assert.Equal("customer-email", cut.Find("label").GetAttribute("for"));
    }

    [Fact]
    public void TwoInputs_GetDistinctIds()
    {
        var a = Render<Input>(p => p.Add(x => x.Label, "A"));
        var b = Render<Input>(p => p.Add(x => x.Label, "B"));

        Assert.NotEqual(a.Find("input").Id, b.Find("input").Id);
    }
}
