using System.Globalization;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;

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
    [InlineData("1,5")]
    [InlineData("1.234,56")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-number")]
    [InlineData("1.2.3")]
    [InlineData("1e40")]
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

    public static TheoryData<decimal, string> FormatNumberInputCases => new()
    {
        { 10.5m, "10.5" },
        { 0.01m, "0.01" },
        { 1234.56m, "1234.56" },
        { 85m, "85" },
        { 85.50m, "85.5" },
        { 0m, "0" },
        { -2.5m, "-2.5" },
    };

    [Theory]
    [MemberData(nameof(FormatNumberInputCases))]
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
            Assert.True(Formatting.TryParseNumberInput("10.5", out var parsed));
            Assert.Equal(10.5m, parsed);

            Assert.Equal("10.5", Formatting.FormatNumberInput(10.5m));
            Assert.Equal("0.01", Formatting.FormatNumberInput(0.01m));
        });
    }
}
