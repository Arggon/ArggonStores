using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;












[Collection(nameof(CultureSensitiveCollection))]
public class FormattingTurnoverTest
{
    [Theory]
    [InlineData(3.5, "3,5")]
    [InlineData(2.34, "2,3")]
    [InlineData(0, "0,0")]
    [InlineData(12.25, "12,3")]
    public void FormatTurnoverRate_RendersOneFractionDigit(decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatTurnoverRate(value));
    }

    [Theory]
    [InlineData(2.5, "+2,5")]
    [InlineData(0.04, "0,0")]
    [InlineData(-0.04, "0,0")]
    [InlineData(-2.34, "-2,3")]
    [InlineData(0, "0,0")]
    public void FormatTurnoverChange_RendersSignedOneFractionDigit(decimal change, string expected)
    {
        Assert.Equal(expected, Formatting.FormatTurnoverChange(change));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void TurnoverFormats_UnderCommaDecimalCulture_UseArgentineSeparators(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {


            Assert.Equal("3,5", Formatting.FormatTurnoverRate(3.5m));
            Assert.Equal("+2,5", Formatting.FormatTurnoverChange(2.5m));
        });
    }
}
