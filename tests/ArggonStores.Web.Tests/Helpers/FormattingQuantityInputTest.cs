using System.Globalization;

namespace ArggonStores.Web.Tests.Helpers;







public class FormattingQuantityInputTest
{
    [Theory]
    [InlineData("2.5")]
    [InlineData("0.001")]
    [InlineData("1.555")]
    [InlineData("25")]
    [InlineData(" 2.5 ")]
    [InlineData("-2.5")]
    [InlineData("1e3")]
    public void TryParseQuantityInput_AcceptsCanonicalDomValues(string text)
    {
        Assert.True(Formatting.TryParseQuantityInput(text, out var value));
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
    public void TryParseQuantityInput_RejectsAmbiguousOrOutOfRangeText(string text)
    {
        Assert.False(Formatting.TryParseQuantityInput(text, out _));
    }
}
