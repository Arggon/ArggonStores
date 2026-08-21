namespace ArggonStores.Web.Tests.Services;

public class FormattingTest
{
    [Theory]
    [InlineData(85, "Unit", "85")]
    [InlineData(2, "Unit", "2")]
    [InlineData(10.4, "Unit", "10")]
    [InlineData(10.5, "Unit", "11")]
    [InlineData(10.6, "Unit", "11")]
    public void FormatQuantity_Unit_ReturnsWholeNumber(decimal value, string unitType, string expected)
    {
        Assert.Equal(expected, Formatting.FormatQuantity(value, unitType));
    }

    [Theory]
    [InlineData(15.6, "Weight", "15.6 kg")]
    [InlineData(0.5, "Weight", "0.5 kg")]
    [InlineData(15.0, "Weight", "15 kg")]
    [InlineData(15.67, "Weight", "15.67 kg")]
    [InlineData(15.65, "Weight", "15.65 kg")]
    [InlineData(85.000, "Weight", "85 kg")]
    public void FormatQuantity_Weight_PreservesDecimalsWithUnit(decimal value, string unitType, string expected)
    {
        Assert.Equal(expected, Formatting.FormatQuantity(value, unitType));
    }

    [Theory]
    [InlineData(85.000, "85")]
    [InlineData(0.500, "0.5")]
    [InlineData(15.350, "15.35")]
    [InlineData(10, "10")]
    [InlineData(0.100, "0.1")]
    public void FormatQuantityValue_TrimsTrailingZeros(decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatQuantityValue(value));
    }

    [Theory]
    [InlineData(85.000, "Unit", "85")]
    [InlineData(10.4, "Unit", "10")]
    [InlineData(0.500, "Weight", "0.5")]
    [InlineData(15.350, "Weight", "15.35")]
    [InlineData(15.0, "Weight", "15")]
    public void FormatQuantityInput_FormatsForEditing(decimal value, string unitType, string expected)
    {
        Assert.Equal(expected, Formatting.FormatQuantityInput(value, unitType));
    }
}
