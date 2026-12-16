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
    [Fact]
    public void Round_ExactDecimalMidpoints()
    {
        var input = 1.005;
        var expected = Math.Round(input, 2);
        Assert.Equal(expected, Money.Round((decimal)input));
    }
}
