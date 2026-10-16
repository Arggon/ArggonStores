using System.Globalization;

namespace ArggonStores.Web.Tests.Services;

// Storefront currency symbol tests (OpenSpec add-storefront-currency-symbol-from-publicstore,
// tasks 3.2): the symbol-parameterized FormatMoney overload renders the store-configured
// symbol and falls back to "$" when the symbol is missing/blank, keeping the canonical
// grouped N2 invariant number format unchanged.
[Collection(nameof(CultureSensitiveCollection))]
public class FormattingCurrencyTest
{
    [Theory]
    [InlineData("₡", 1234.5, "₡1.234,50")]
    [InlineData("S/", 1234.5, "S/1.234,50")]
    [InlineData("€", 0, "€0,00")]
    [InlineData("US$", 12345.67, "US$12.345,67")]
    public void FormatMoney_WithConfiguredSymbol_PrefixesCanonicalNumberFormat(string symbol, decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatMoney(value, symbol));
    }

    [Theory]
    [InlineData(null, 1234.5, "$1.234,50")]
    [InlineData("", 1234.5, "$1.234,50")]
    [InlineData("   ", 1234.5, "$1.234,50")]
    [InlineData(null, 0, "$0,00")]
    public void FormatMoney_WithMissingOrBlankSymbol_FallsBackToDefaultDollar(string? symbol, decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatMoney(value, symbol));
    }

    [Fact]
    public void FormatMoney_WithSymbol_KeepsArgentineGroupedTwoDecimals_UnderAnyCulture()
    {
        // Locale-independent: the pinned ARS format holds under a dot-decimal host culture too.
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            Assert.Equal("₡1.234,50", Formatting.FormatMoney(1234.5m, "₡"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
