using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Culture-rule tests for the DonutChart number formats
/// (task-donutchart-culture-format): the legend share and the compact center
/// total render through <see cref="Formatting"/> helpers under the dashboard
/// page's one documented rule — invariant culture — so a comma-decimal locale
/// can no longer mix "60,0%" (chart) with "3.5" (page) separators, and the
/// SVG geometry numbers stay dot-decimal.
/// </summary>
/// <remarks>
/// The locale assertions mutate the process culture, so the class joins the
/// non-parallel <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class FormattingChartTest
{
    [Theory]
    [InlineData(60, "60.0")]
    [InlineData(40, "40.0")]
    [InlineData(33.33, "33.3")]
    [InlineData(0, "0.0")]
    [InlineData(100, "100.0")]
    [InlineData(12.25, "12.3")] // decimal display rounding: half away from zero
    public void FormatSharePercent_RendersOneInvariantFractionDigit(decimal share, string expected)
    {
        Assert.Equal(expected, Formatting.FormatSharePercent(share));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(80, "80")]
    [InlineData(999, "999")]
    [InlineData(1000, "1k")]
    [InlineData(12345, "12.3k")]
    [InlineData(1234567, "1.2m")]
    [InlineData(2000000, "2m")]
    public void FormatCompactUnits_RendersCompactInvariantUnits(decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatCompactUnits(value));
    }

    [Theory]
    [InlineData(452.3893421169302, "452.3893421169302")] // shortest round-trippable form
    [InlineData(0, "0")]
    [InlineData(-123.25, "-123.25")]
    public void FormatSvgNumber_RendersRoundTrippableInvariantDouble(double value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatSvgNumber(value));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void ChartFormats_UnderCommaDecimalCulture_StayInvariant(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            // The chart sits on the dashboard page next to invariant money and
            // quantity values; its own labels must keep the same separators.
            Assert.Equal("3.5", Formatting.FormatSharePercent(3.5m));
            Assert.Equal("12.3k", Formatting.FormatCompactUnits(12345m));
            Assert.Equal("452.39", Formatting.FormatSvgNumber(452.39));
        });
    }
}
