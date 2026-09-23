using System.Globalization;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Grammar tests for the shared number-input helpers (bug-decimal-culture-bind-trap-money-inputs):
/// every money, stock and quantity input parses the canonical HTML floating-point number the
/// browser serializes for a <c>type="number"</c> input, and renders its <c>value</c>/boxed
/// decimal attributes in the same invariant form, whatever the browser locale.
/// </summary>
/// <remarks>
/// The round-trip assertions run under comma-decimal cultures, so the class joins the
/// non-parallel <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class FormattingNumberInputTest
{
    [Theory]
    [InlineData("10.5")]
    [InlineData("0.01")]
    [InlineData("85")]
    [InlineData(" 2.5 ")]
    [InlineData("1e3")]
    [InlineData("-2.5")]
    public void TryParseNumberInput_AcceptsCanonicalDomValues(string text)
    {
        Assert.True(Formatting.TryParseNumberInput(text, out var value));
        Assert.Equal(
            decimal.Parse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture),
            value);
    }

    [Theory]
    [InlineData("1,5")]        // comma-grouped: 15 under invariant NumberStyles.Number, 1.5 under es-AR
    [InlineData("1.234,56")]   // locale-formatted text is not a valid floating-point number
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-number")]
    [InlineData("1.2.3")]
    [InlineData("1e40")]       // outside decimal range
    [InlineData("NaN")]
    public void TryParseNumberInput_RejectsAmbiguousOrOutOfRangeText(string text)
    {
        Assert.False(Formatting.TryParseNumberInput(text, out _));
    }

    [Theory]
    [InlineData("10.5")]
    [InlineData("1,5")]
    [InlineData("")]
    public void TryParseQuantityInput_SharesTheNumberInputGrammar(string text)
    {
        Assert.Equal(
            Formatting.TryParseNumberInput(text, out var expected),
            Formatting.TryParseQuantityInput(text, out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData(10.5, "10.5")]
    [InlineData(0.01, "0.01")]
    [InlineData(1234.56, "1234.56")]   // never "1,234.56" or "1.234,56"
    [InlineData(85, "85")]
    [InlineData(85.50, "85.5")]
    [InlineData(0, "0")]
    [InlineData(-2.5, "-2.5")]
    public void FormatNumberInput_RendersInvariantDomText(decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatNumberInput(value));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void NumberInput_UnderCommaDecimalCulture_RoundTripsInvariantly(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            // A culture-sensitive parse reads "10.5" as 105; the invariant one must not.
            Assert.True(Formatting.TryParseNumberInput("10.5", out var parsed));
            Assert.Equal(10.5m, parsed);

            // A culture-sensitive render emits "10,5" — invalid DOM for a number input.
            Assert.Equal("10.5", Formatting.FormatNumberInput(10.5m));
            Assert.Equal("0.01", Formatting.FormatNumberInput(0.01m));
        });
    }
}
