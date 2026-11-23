using ArggonStores.Shared.Cart;

namespace ArggonStores.Web.Tests.Helpers;






public class SaturatingMathTest
{


    [Fact]
    public void Add_PositiveValues_Sums()
    {
        Assert.Equal(7m, SaturatingMath.Add(3m, 4m));
    }

    [Fact]
    public void Add_NegativeValues_Subtracts()
    {
        Assert.Equal(-1m, SaturatingMath.Add(3m, -4m));
    }

    [Fact]
    public void Add_BeyondMaxValue_SaturatesInsteadOfThrowing()
    {
        Assert.Equal(decimal.MaxValue, SaturatingMath.Add(decimal.MaxValue, 1m));
    }

    [Fact]
    public void Add_BeyondMinValue_SaturatesInsteadOfThrowing()
    {
        Assert.Equal(decimal.MinValue, SaturatingMath.Add(decimal.MinValue, -1m));
    }

    [Fact]
    public void Add_AtBounds_IsExact()
    {
        Assert.Equal(decimal.MaxValue, SaturatingMath.Add(decimal.MaxValue, 0m));
        Assert.Equal(decimal.MinValue, SaturatingMath.Add(decimal.MinValue, 0m));
    }



    [Fact]
    public void Multiply_PositiveValues_Products()
    {
        Assert.Equal(12m, SaturatingMath.Multiply(3m, 4m));
    }

    [Fact]
    public void Multiply_ByZero_IsZeroWithoutThrowing()
    {
        Assert.Equal(0m, SaturatingMath.Multiply(0m, decimal.MaxValue));
        Assert.Equal(0m, SaturatingMath.Multiply(decimal.MaxValue, 0m));
    }

    [Fact]
    public void Multiply_SameSignOverflow_SaturatesAtMaxValue()
    {
        Assert.Equal(decimal.MaxValue, SaturatingMath.Multiply(decimal.MaxValue, 2m));
        Assert.Equal(decimal.MaxValue, SaturatingMath.Multiply(decimal.MinValue, -2m));
    }

    [Fact]
    public void Multiply_OppositeSignOverflow_SaturatesAtMinValue()
    {
        Assert.Equal(decimal.MinValue, SaturatingMath.Multiply(decimal.MaxValue, -2m));

        Assert.Equal(decimal.MinValue, SaturatingMath.Multiply(decimal.MinValue, 2m));
        Assert.Equal(decimal.MinValue, SaturatingMath.Multiply(decimal.MinValue, decimal.MaxValue));
    }



    [Fact]
    public void Sum_Empty_IsZero()
    {
        Assert.Equal(0m, SaturatingMath.Sum([]));
    }

    [Fact]
    public void Sum_MixedSigns_SumsBeforeClamp()
    {

        Assert.Equal(5m, SaturatingMath.Sum([-5m, 10m]));
    }

    [Fact]
    public void Sum_AllNegative_FloorsAtZero()
    {
        Assert.Equal(0m, SaturatingMath.Sum([-5m, -2m]));
    }

    [Fact]
    public void Sum_NearMaxValue_SaturatesInsteadOfThrowing()
    {
        Assert.Equal(decimal.MaxValue, SaturatingMath.Sum([decimal.MaxValue - 1m, decimal.MaxValue - 1m]));
    }

    [Fact]
    public void Sum_TwoMinValues_SaturatesDownwardAndFloorsAtZero()
    {

        Assert.Equal(0m, SaturatingMath.Sum([decimal.MinValue, decimal.MinValue]));
    }

    [Fact]
    public void Sum_MinValueSaturatedThenPositive_DoesNotLatch()
    {


        Assert.Equal(0m, SaturatingMath.Sum([decimal.MinValue, decimal.MinValue, 10m]));
    }

    [Fact]
    public void Sum_ManyMaxValues_SaturatesWithoutThrowing()
    {
        Assert.Equal(decimal.MaxValue, SaturatingMath.Sum(Enumerable.Range(0, 100).Select(_ => decimal.MaxValue)));
    }
}
