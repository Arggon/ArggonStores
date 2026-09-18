using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Components.UI;

/// <summary>
/// Attribute-splat hardening of the UI <see cref="Button"/> (OpenSpec change
/// harden-button-splat-on-blocklist, issue #299): attributes whose name starts
/// with "on" passed through <c>AdditionalAttributes</c> must never reach the
/// rendered <c>&lt;button&gt;</c> — in Debug builds the render fails fast with
/// an <see cref="InvalidOperationException"/> naming the offending attribute —
/// while allowed attributes (<c>data-*</c>, <c>aria-*</c>, <c>id</c>,
/// <c>title</c>, <c>style</c>) are splatted normally and <c>class</c> stays
/// consumed by the component's computed classes (issue #265).
/// </summary>
public class ButtonTest : BunitContext
{
    public ButtonTest()
    {
        // The component injects ILogger<Button>; register a no-op logger so
        // component activation never depends on default service resolution.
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
        // Spec scenario "Caller passes an inline event handler through the
        // splat": with the on* attribute filtered out, the remainder of the
        // splat is exactly what may land on the <button>. The blocking itself
        // is covered by Render_WithOnAttribute_ThrowsInDebug (Debug fail-fast)
        // and Render_WithMixedCasingOnAttribute_StillBlocked (release
        // filtering), so this test renders the filtered splat directly.
        var cut = RenderButton(new Dictionary<string, object>
        {
            ["data-testid"] = "storefront-add-1",
            ["aria-label"] = "Add to cart",
        });

        var button = cut.Find("button");
        Assert.Equal("storefront-add-1", button.GetAttribute("data-testid"));
        Assert.Equal("Add to cart", button.GetAttribute("aria-label"));
        // bUnit renders the component's @onclick EventCallback as an internal
        // blazor:onclick attribute; a literal onclick attribute must not exist.
        Assert.False(button.HasAttribute("onclick"));
    }

    [Fact]
    public void Render_WithMixedCasingOnAttribute_StillBlocked()
    {
        // Spec scenario "Attribute name casing is ignored": every on-prefixed
        // casing variant is treated as an event-handler attribute and blocked.
#if DEBUG
        // Debug fails fast, naming the offending key.
        var upper = Assert.Throws<InvalidOperationException>(() => RenderButton(
            new Dictionary<string, object> { ["ONCLICK"] = "evil()" }));
        Assert.Contains("ONCLICK", upper.Message);

        var pascal = Assert.Throws<InvalidOperationException>(() => RenderButton(
            new Dictionary<string, object> { ["OnMouseOver"] = "evil()" }));
        Assert.Contains("OnMouseOver", pascal.Message);
#else
        // Release logs a warning and drops the attributes; allowed ones still land.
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
        // Spec scenario "Debug build fails fast": the test suite runs with
        // DEBUG defined, so splatting an on* attribute must abort rendering
        // with an exception identifying the offending attribute name.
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

        // The component's computed classes stay intact...
        Assert.NotNull(classAttribute);
        Assert.Contains("btn-spring", classAttribute);
        // ...and the custom class from the splat is merged into them (#265).
        Assert.Contains("w-full", classAttribute);

        // `class` must be consumed by GetClasses(), never splatted: leaking it
        // through @attributes would duplicate the value next to the merged copy.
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
        // Tailwind v4 preflight leaves <button> at cursor:default (issue #22);
        // the primitive's baseStyles must restore the pointer affordance.
        var cut = RenderButton();

        var classAttribute = cut.Find("button").GetAttribute("class");
        Assert.NotNull(classAttribute);
        Assert.Contains("cursor-pointer", classAttribute);
        // The disabled: variant (added only when disabled/loading) must not be
        // present on an enabled button.
        Assert.DoesNotContain("disabled:cursor-not-allowed", classAttribute);
    }

    [Fact]
    public void Render_Disabled_KeepsCursorNotAllowedOverPointer()
    {
        // The disabled: variant wins the cascade over baseStyles' cursor-pointer
        // (pseudo-class adds specificity), preserving the not-allowed affordance.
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
        // On a component, @onclick="Handler" does not wire a DOM event: the
        // compiler emits an onclick component attribute that falls into
        // AdditionalAttributes and is rejected by the on* denylist (issue
        // #299). Callers must wire handlers through the declared OnClick
        // parameter, which stays functional.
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
