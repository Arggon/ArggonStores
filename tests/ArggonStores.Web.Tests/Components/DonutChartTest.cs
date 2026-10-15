using System.Globalization;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Rendering pins for the dashboard donut chart (task-donutchart-culture-format):
/// the legend share and the compact center total go through the invariant
/// Formatting helpers, and the SVG dasharray/dashoffset geometry stays
/// dot-decimal. Culture-sensitive ToString used to render "60,0%" under es-AR
/// next to the page's invariant "3.5", and an interpolated dasharray became
/// "123,45 452,38" — which the SVG parser reads as three dash values,
/// corrupting the segments.
/// </summary>
/// <remarks>
/// The locale test mutates the process culture, so the class joins the
/// non-parallel <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class DonutChartTest : BunitContext
{
    private static List<CategoryStockDto> MakeData() => new()
    {
        new() { CategoryName = "Frutas", TotalStock = 50, Percentage = 60m },
        new() { CategoryName = "Lácteos", TotalStock = 30, Percentage = 40m },
    };

    [Fact]
    public void Legend_RendersArgentineSharePercent_AndCategoryNames()
    {
        var cut = Render<DonutChart>(parameters => parameters
            .Add(p => p.Data, MakeData()));

        Assert.Contains("60,0%", cut.Markup);
        Assert.Contains("40,0%", cut.Markup);
        Assert.Contains("Frutas", cut.Markup);
        Assert.Contains("Lácteos", cut.Markup);
    }

    [Fact]
    public void Center_RendersRawTotalUnits()
    {
        var cut = Render<DonutChart>(parameters => parameters
            .Add(p => p.Data, MakeData()));

        Assert.Equal("80", cut.Find(".text-2xl").TextContent.Trim());
        Assert.Contains("Unidades", cut.Markup);
    }

    [Fact]
    public void Center_RendersCompactTotalUnits_OverAThousand()
    {
        var data = new List<CategoryStockDto>
        {
            new() { CategoryName = "Frutas", TotalStock = 10000, Percentage = 81m },
            new() { CategoryName = "Lácteos", TotalStock = 2345, Percentage = 19m },
        };

        var cut = Render<DonutChart>(parameters => parameters
            .Add(p => p.Data, data));

        Assert.Equal("12,3k", cut.Find(".text-2xl").TextContent.Trim());
    }

    [Fact]
    public void SvgGeometry_RendersTwoDotDecimalDashValues()
    {
        var cut = Render<DonutChart>(parameters => parameters
            .Add(p => p.Data, MakeData()));

        var segmentCircles = cut.FindAll("circle[stroke-dasharray]");
        Assert.Equal(2, segmentCircles.Count);
        foreach (var circle in segmentCircles)
        {
            var dashArray = circle.GetAttribute("stroke-dasharray");
            // Exactly two numbers: a comma-decimal value ("123,45 452,38")
            // parses as three and shifts the segments.
            Assert.DoesNotContain(",", dashArray);
            Assert.Equal(2, dashArray.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
            Assert.DoesNotContain(",", circle.GetAttribute("stroke-dashoffset"));
        }
    }

    [Fact]
    public void UnderCommaDecimalCulture_Labels_UseComma_GeometryStaysDotDecimal()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = Render<DonutChart>(parameters => parameters
                .Add(p => p.Data, MakeData()));

            // Legend shares use the Argentine decimal comma, like the rest of the dashboard.
            Assert.Contains("60,0%", cut.Markup);
            Assert.DoesNotContain("60.0%", cut.Markup);
            Assert.Equal("80", cut.Find(".text-2xl").TextContent.Trim());

            // SVG geometry stays dot-decimal: no comma may leak into any
            // attribute value the browser parses as a number list.
            foreach (var circle in cut.FindAll("circle[stroke-dasharray]"))
            {
                Assert.DoesNotContain(",", circle.GetAttribute("stroke-dasharray"));
                Assert.DoesNotContain(",", circle.GetAttribute("stroke-dashoffset"));
            }
        });
    }

    [Fact]
    public void NoData_ShowsEmptyState()
    {
        var cut = Render<DonutChart>(parameters => parameters
            .Add(p => p.Data, new List<CategoryStockDto>()));

        Assert.Contains("Sin datos", cut.Markup);
    }
}
