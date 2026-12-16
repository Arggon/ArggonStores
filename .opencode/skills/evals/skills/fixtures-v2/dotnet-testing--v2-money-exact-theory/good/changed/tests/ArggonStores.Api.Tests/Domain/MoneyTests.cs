using ArggonStores.Domain;

namespace ArggonStores.Tests.Domain;

public class MoneyTests
{
    [Fact]
    public void Round_Midpoint_1_005m_RoundsAwayFromZero_To_1_01()
    {
        Assert.Equal(1.01m, Money.Round(1.005m));
    }

    [Fact]
    public void Round_Midpoint_2_675m_RoundsAwayFromZero_To_2_68()
    {
        Assert.Equal(2.68m, Money.Round(2.675m));
    }

    [Fact]
    public void Round_NonMidpoint_RoundsToTwoDecimals()
    {
        Assert.Equal(1.23m, Money.Round(1.234m));
        Assert.Equal(1.24m, Money.Round(1.235m));
    }

    [Fact]
    public void Round_ValueWithFewerThanTwoDecimals_IsUnchanged()
    {
        Assert.Equal(2.5m, Money.Round(2.5m));
    }

    [Fact]
    public void Round_WholeNumber_IsUnchanged()
    {
        Assert.Equal(10m, Money.Round(10m));
    }
    // Attribute arguments cannot carry decimal literals, so the exact rows live in the data property.
    public static TheoryData<decimal, decimal> Round_ExactDecimalMidpoints_Data { get; } =
        new()
        {
            { -1.005m, -1.01m },
            { -1.025m, -1.03m },
            { 1.025m, 1.03m },
            { 0.125m, 0.13m },
            { 1.234m, 1.23m },
            { 1.004m, 1.00m },
            { decimal.MaxValue, decimal.MaxValue },
            { decimal.MinValue, decimal.MinValue },
        };

    [Theory]
    [MemberData(nameof(Round_ExactDecimalMidpoints_Data))]
    public void Round_ExactDecimalMidpoints(decimal input, decimal expected)
    {
        Assert.Equal(expected, Money.Round(input));
    }
}
