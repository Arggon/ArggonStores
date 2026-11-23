using System.Globalization;

using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;











[Collection(nameof(CultureSensitiveCollection))]
public class FormattingMoneyInputTest
{
    [Theory]
    [InlineData("10.5", "10.5")]
    [InlineData("10,5", "10.5")]
    [InlineData("10,50", "10.5")]
    [InlineData("1500", "1500")]
    [InlineData("0", "0")]
    [InlineData("0.01", "0.01")]
    [InlineData("10.", "10")]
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
    [InlineData("-5")]
    [InlineData("+5")]
    [InlineData("1e3")]
    [InlineData("1 500")]
    [InlineData("1.2.3")]
    [InlineData("1,2,3")]
    [InlineData("1.234,56")]
    [InlineData("1,200.50")]
    [InlineData("1,500")]
    [InlineData("1.500")]
    [InlineData("0,125")]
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

            Assert.True(Formatting.TryParseMoneyInput("10.5", out var dotDecimal));
            Assert.Equal(10.5m, dotDecimal);

            Assert.True(Formatting.TryParseMoneyInput("10,5", out var commaDecimal));
            Assert.Equal(10.5m, commaDecimal);

            Assert.False(Formatting.TryParseMoneyInput("1.500", out _));
            Assert.False(Formatting.TryParseMoneyInput("1,500", out _));
        });
    }
}
