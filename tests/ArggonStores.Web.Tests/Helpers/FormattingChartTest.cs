using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;













[Collection(nameof(CultureSensitiveCollection))]
public class FormattingChartTest
{
    [Theory]
    [InlineData(60, "60,0")]
    [InlineData(40, "40,0")]
    [InlineData(33.33, "33,3")]
    [InlineData(0, "0,0")]
    [InlineData(100, "100,0")]
    [InlineData(12.25, "12,3")]
    public void FormatSharePercent_RendersOneFractionDigit(decimal share, string expected)
    {
        Assert.Equal(expected, Formatting.FormatSharePercent(share));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(80, "80")]
    [InlineData(999, "999")]
    [InlineData(1000, "1k")]
    [InlineData(12345, "12,3k")]
    [InlineData(1234567, "1,2m")]
    [InlineData(2000000, "2m")]
    public void FormatCompactUnits_RendersCompactUnits(decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatCompactUnits(value));
    }

    [Theory]
    [InlineData(452.3893421169302, "452.3893421169302")]
    [InlineData(0, "0")]
    [InlineData(-123.25, "-123.25")]
    public void FormatSvgNumber_RendersRoundTrippableInvariantDouble(double value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatSvgNumber(value));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void ChartFormats_UnderCommaDecimalCulture_UseArgentineSeparators(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {


            Assert.Equal("3,5", Formatting.FormatSharePercent(3.5m));
            Assert.Equal("12,3k", Formatting.FormatCompactUnits(12345m));
            Assert.Equal("452.39", Formatting.FormatSvgNumber(452.39));
        });
    }
}
