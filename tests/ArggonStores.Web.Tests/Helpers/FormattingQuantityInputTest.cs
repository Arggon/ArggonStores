using System.Globalization;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Grammar tests for the shared number-input parse helper (bug-cart-quantity-culture-parse):
/// it accepts exactly the canonical HTML floating-point number the DOM serializes for a
/// <c>type="number"</c> input, and rejects ambiguous/out-of-range text so callers can surface
/// the rejection instead of committing a locale-guessed value.
/// </summary>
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
    [InlineData("1,5")]        // comma-grouped: 15 under invariant NumberStyles.Number, 1.5 under es-AR
    [InlineData("1.234,56")]   // locale-formatted text is not a valid floating-point number
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-number")]
    [InlineData("1.2.3")]
    [InlineData("1e40")]       // outside decimal range
    [InlineData("NaN")]
    public void TryParseQuantityInput_RejectsAmbiguousOrOutOfRangeText(string text)
    {
        Assert.False(Formatting.TryParseQuantityInput(text, out _));
    }
}
