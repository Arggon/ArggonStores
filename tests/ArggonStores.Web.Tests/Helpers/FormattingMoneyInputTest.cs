using System.Globalization;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Grammar tests for the checkout cash amount helper (bug-checkout-payment-text-money-culture):
/// a text money input takes "." or "," as its single decimal separator — the cashier's keyboard
/// decides, never the current culture — and refuses grouped, mixed or malformed text instead of
/// guessing a 10x/1000x value.
/// </summary>
/// <remarks>
/// The round-trip assertions run under comma- and dot-decimal cultures, so the class joins the
/// non-parallel <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class FormattingMoneyInputTest
{
    [Theory]
    [InlineData("10.5", "10.5")]
    [InlineData("10,5", "10.5")]   // comma decimal: the es-AR keyboard spelling
    [InlineData("10,50", "10.5")]
    [InlineData("1500", "1500")]   // whole amounts carry no separator at all
    [InlineData("0", "0")]
    [InlineData("0.01", "0.01")]
    [InlineData("10.", "10")]      // transient typing state: "10." means 10
    [InlineData("10,", "10")]
    [InlineData(".5", "0.5")]
    [InlineData(",5", "0.5")]
    [InlineData(" 10,5 ", "10.5")]
    public void TryParseMoneyInput_AcceptsEitherDecimalSeparator(string text, string expected)
    {
        Assert.True(Formatting.TryParseMoneyInput(text, out var value));
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("10a")]
    [InlineData("-5")]         // cash received is never signed
    [InlineData("+5")]
    [InlineData("1e3")]
    [InlineData("1 500")]      // no grouping, no inner whitespace
    [InlineData("1.2.3")]
    [InlineData("1,2,3")]
    [InlineData("1.234,56")]   // grouped text is ambiguous under every culture
    [InlineData("1,200.50")]
    [InlineData("1,500")]      // three-digit tail: 1.5 or 1500? Refused, never guessed
    [InlineData("1.500")]
    [InlineData("0,125")]      // more fraction digits than a cent
    [InlineData("10.555")]
    [InlineData("99999999999999999999999999999999")]
    public void TryParseMoneyInput_RejectsGroupedMixedOrMalformedText(string? text)
    {
        Assert.False(Formatting.TryParseMoneyInput(text, out _));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    [InlineData("en-US")]
    public void TryParseMoneyInput_IsCultureIndependent(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            // 105 is what the previous culture-sensitive decimal.TryParse produced for "10.5" under es-AR.
            Assert.True(Formatting.TryParseMoneyInput("10.5", out var dotDecimal));
            Assert.Equal(10.5m, dotDecimal);

            Assert.True(Formatting.TryParseMoneyInput("10,5", out var commaDecimal));
            Assert.Equal(10.5m, commaDecimal);

            Assert.False(Formatting.TryParseMoneyInput("1.500", out _));
            Assert.False(Formatting.TryParseMoneyInput("1,500", out _));
        });
    }
}
