using System.Globalization;
using ArggonStores.Shared.Formatting;

namespace ArggonStores.Web.Tests.Services;

[Collection(nameof(CultureSensitiveCollection))]
public class MoneyFormatTest
{
    [Theory]
    [InlineData(20000, "$20.000,00")]
    [InlineData(0, "$0,00")]
    [InlineData(1290.5, "$1.290,50")]
    [InlineData(1234567.891, "$1.234.567,89")]
    [InlineData(-1500, "-$1.500,00")]
    public void Format_RendersArgentineStyle(decimal value, string expected)
        => Assert.Equal(expected, MoneyFormat.Format(value));

    [Theory]
    [InlineData(1000, "+$1.000,00")]
    [InlineData(-1000, "-$1.000,00")]
    [InlineData(0, "$0,00")]
    public void FormatSigned_PrefixesPlusOnlyForPositive(decimal value, string expected)
        => Assert.Equal(expected, MoneyFormat.FormatSigned(value));

    [Theory]
    [InlineData("en-US")]
    [InlineData("es-AR")]
    public void Format_IsIndependentOfHostCulture(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("$20.000,00", MoneyFormat.Format(20000m));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
