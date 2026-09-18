using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Components.UI;

/// <summary>
/// Attribute-splat hardening of the UI <see cref="LoadingSpinner"/> (issue #18,
/// same pattern as #299): on* attributes (an onerror on an SVG being a classic
/// XSS vector) must never reach the rendered <c>&lt;svg&gt;</c>, and a splatted
/// <c>class</c> is merged into the computed classes.
/// </summary>
public class LoadingSpinnerTest : BunitContext
{
    public LoadingSpinnerTest()
    {
        Services.AddSingleton<ILogger<LoadingSpinner>>(NullLogger<LoadingSpinner>.Instance);
    }

    private IRenderedComponent<LoadingSpinner> RenderSpinner(
        Dictionary<string, object>? additionalAttributes = null)
    {
        return Render<LoadingSpinner>(p =>
        {
            if (additionalAttributes is not null)
            {
                p.Add(x => x.AdditionalAttributes, additionalAttributes);
            }
        });
    }

    [Fact]
    public void Render_WithAllowedAttributes_SplatsThemOntoSvg()
    {
        var cut = RenderSpinner(new Dictionary<string, object>
        {
            ["data-testid"] = "loading-indicator",
            ["aria-label"] = "Loading",
            ["role"] = "status",
        });

        var svg = cut.Find("svg");
        Assert.Equal("loading-indicator", svg.GetAttribute("data-testid"));
        Assert.Equal("Loading", svg.GetAttribute("aria-label"));
        Assert.Equal("status", svg.GetAttribute("role"));
    }

#if DEBUG
    [Fact]
    public void Render_WithOnError_ThrowsInDebug()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => RenderSpinner(
            new Dictionary<string, object> { ["onerror"] = "evil()" }));

        Assert.Contains("onerror", exception.Message);
    }

    [Fact]
    public void Render_WithMixedCasingOnAttribute_ThrowsNamingOffender()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => RenderSpinner(
            new Dictionary<string, object> { ["OnMouseOver"] = "evil()" }));

        Assert.Contains("OnMouseOver", exception.Message);
    }
#else
    [Fact]
    public void Render_WithOnAttribute_DropsItAndKeepsAllowed()
    {
        var cut = RenderSpinner(new Dictionary<string, object>
        {
            ["onerror"] = "evil()",
            ["OnMouseOver"] = "evil()",
            ["data-testid"] = "loading-indicator",
        });

        var svg = cut.Find("svg");
        Assert.False(svg.HasAttribute("onerror"));
        Assert.False(svg.HasAttribute("OnMouseOver"));
        Assert.Equal("loading-indicator", svg.GetAttribute("data-testid"));
    }
#endif

    [Fact]
    public void Render_WithClassAttribute_MergesCaseInsensitivelyIntoComputedClasses()
    {
        var cut = RenderSpinner(new Dictionary<string, object> { ["CLASS"] = "text-3xl" });

        var classAttribute = cut.Find("svg").GetAttribute("class");

        Assert.NotNull(classAttribute);
        Assert.Contains("animate-spin", classAttribute);
        Assert.Contains("text-3xl", classAttribute);
    }

    [Fact]
    public void Render_WithClassParameter_KeepsItAndComputedClassesIntact()
    {
        var cut = Render<LoadingSpinner>(p => p.Add(x => x.Class, "text-2xl"));

        var classAttribute = cut.Find("svg").GetAttribute("class");

        Assert.NotNull(classAttribute);
        Assert.Contains("animate-spin", classAttribute);
        Assert.Contains("text-2xl", classAttribute);
    }
}
