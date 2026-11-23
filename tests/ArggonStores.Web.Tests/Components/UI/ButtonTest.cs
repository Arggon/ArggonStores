using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Components.UI;











public class ButtonTest : BunitContext
{
    public ButtonTest()
    {


        Services.AddSingleton<ILogger<Button>>(NullLogger<Button>.Instance);
    }

    private IRenderedComponent<Button> RenderButton(
        Dictionary<string, object>? additionalAttributes = null)
    {
        return Render<Button>(p =>
        {
            if (additionalAttributes is not null)
            {
                p.Add(x => x.AdditionalAttributes, additionalAttributes);
            }

            p.Add(x => x.ChildContent, "Add to cart");
        });
    }

    [Fact]
    public void Render_WithOnAttribute_SplatsAllowedAttributesOnly()
    {






        var cut = RenderButton(new Dictionary<string, object>
        {
            ["data-testid"] = "storefront-add-1",
            ["aria-label"] = "Add to cart",
        });

        var button = cut.Find("button");
        Assert.Equal("storefront-add-1", button.GetAttribute("data-testid"));
        Assert.Equal("Add to cart", button.GetAttribute("aria-label"));


        Assert.False(button.HasAttribute("onclick"));
    }

    [Fact]
    public void Render_WithMixedCasingOnAttribute_StillBlocked()
    {


#if DEBUG

        var upper = Assert.Throws<InvalidOperationException>(() => RenderButton(
            new Dictionary<string, object> { ["ONCLICK"] = "evil()" }));
        Assert.Contains("ONCLICK", upper.Message);

        var pascal = Assert.Throws<InvalidOperationException>(() => RenderButton(
            new Dictionary<string, object> { ["OnMouseOver"] = "evil()" }));
        Assert.Contains("OnMouseOver", pascal.Message);
#else
        
        var cut = RenderButton(new Dictionary<string, object>
        {
            ["ONCLICK"] = "evil()",
            ["OnMouseOver"] = "evil()",
            ["data-testid"] = "storefront-add-1",
        });

        var button = cut.Find("button");
        Assert.False(button.HasAttribute("ONCLICK"));
        Assert.False(button.HasAttribute("OnMouseOver"));
        Assert.Equal("storefront-add-1", button.GetAttribute("data-testid"));
#endif
    }

#if DEBUG
    [Fact]
    public void Render_WithOnAttribute_ThrowsInDebug()
    {



        var exception = Assert.Throws<InvalidOperationException>(() => RenderButton(
            new Dictionary<string, object> { ["onclick"] = "evil()" }));

        Assert.Contains("onclick", exception.Message);
    }
#endif

    [Fact]
    public void Render_WithOnlyAllowedAttributes_DoesNotThrow()
    {
        var cut = RenderButton(new Dictionary<string, object>
        {
            ["data-testid"] = "checkout-submit",
            ["aria-label"] = "Confirm",
            ["title"] = "Confirm",
            ["style"] = "width:100%",
            ["id"] = "checkout-submit-button",
        });

        var button = cut.Find("button");
        Assert.Equal("checkout-submit", button.GetAttribute("data-testid"));
        Assert.Equal("Confirm", button.GetAttribute("aria-label"));
        Assert.Equal("Confirm", button.GetAttribute("title"));
        Assert.Equal("width:100%", button.GetAttribute("style"));
        Assert.Equal("checkout-submit-button", button.GetAttribute("id"));
    }

    [Fact]
    public void Render_WithClassAttribute_ClassExcludedFromSplatAndComputedClassesIntact()
    {
        var cut = RenderButton(new Dictionary<string, object> { ["class"] = "w-full" });

        var button = cut.Find("button");
        var classAttribute = button.GetAttribute("class");


        Assert.NotNull(classAttribute);
        Assert.Contains("btn-spring", classAttribute);

        Assert.Contains("w-full", classAttribute);



        Assert.Equal(1, classAttribute.Split(' ').Count(token => token == "w-full"));
    }

    [Fact]
    public void Render_WithoutAdditionalAttributes_RendersNormal()
    {
        var cut = RenderButton();

        var button = cut.Find("button");
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("Add to cart", button.TextContent);
        Assert.False(button.HasAttribute("disabled"));
        Assert.False(button.HasAttribute("onclick"));
    }

    [Fact]
    public void Render_Enabled_HasCursorPointer()
    {


        var cut = RenderButton();

        var classAttribute = cut.Find("button").GetAttribute("class");
        Assert.NotNull(classAttribute);
        Assert.Contains("cursor-pointer", classAttribute);


        Assert.DoesNotContain("disabled:cursor-not-allowed", classAttribute);
    }

    [Fact]
    public void Render_Disabled_KeepsCursorNotAllowedOverPointer()
    {


        var cut = Render<Button>(p =>
        {
            p.Add(x => x.Disabled, true);
            p.Add(x => x.ChildContent, "Add to cart");
        });

        var classAttribute = cut.Find("button").GetAttribute("class");
        Assert.NotNull(classAttribute);
        Assert.Contains("cursor-pointer", classAttribute);
        Assert.Contains("disabled:cursor-not-allowed", classAttribute);
    }

    [Fact]
    public void Click_WithOnClickParameter_InvokesCallback()
    {





        var clicked = 0;

        var cut = Render<Button>(p =>
        {
            p.Add(x => x.OnClick, EventCallback.Factory.Create<MouseEventArgs>(this, () => clicked++));
            p.Add(x => x.ChildContent, "Add to cart");
        });

        cut.Find("button").Click();

        Assert.Equal(1, clicked);
    }
}
