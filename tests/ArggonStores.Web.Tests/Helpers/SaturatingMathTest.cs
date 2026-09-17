using ArggonStores.Shared.Cart;

namespace ArggonStores.Web.Tests.Helpers;

// Unit tests for the shared saturating-decimal helper (bug-issue-48 class, PR #172
// follow-up): cart values hydrate from localStorage unvalidated, and decimal
// operators throw OverflowException instead of wrapping, so every arithmetic seam
// over crafted data must saturate at the decimal bounds. The Sum clamp here is the
// single accumulation core also pinned (from the caller side) by CartQuantityMathTest.
public class SaturatingMathTest
{
    // ── Add ────────────────────────────────────────────────────────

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

    // ── Multiply ───────────────────────────────────────────────────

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
        // MinValue * 2 overflows downward: the result stays at the lower bound.
        Assert.Equal(decimal.MinValue, SaturatingMath.Multiply(decimal.MinValue, 2m));
        Assert.Equal(decimal.MinValue, SaturatingMath.Multiply(decimal.MinValue, decimal.MaxValue));
    }

    // ── Sum ────────────────────────────────────────────────────────

    [Fact]
    public void Sum_Empty_IsZero()
    {
        Assert.Equal(0m, SaturatingMath.Sum([]));
    }

    [Fact]
    public void Sum_MixedSigns_SumsBeforeClamp()
    {
        // -5 + 10 = 5 is legitimate data; clamping happens on the total.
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
        // A naive accumulation would throw OverflowException going below MinValue.
        Assert.Equal(0m, SaturatingMath.Sum([decimal.MinValue, decimal.MinValue]));
    }

    [Fact]
    public void Sum_MinValueSaturatedThenPositive_DoesNotLatch()
    {
        // Downward saturation must not latch: a positive line after extreme
        // negatives still contributes before the final floor.
        Assert.Equal(0m, SaturatingMath.Sum([decimal.MinValue, decimal.MinValue, 10m]));
    }

    [Fact]
    public void Sum_ManyMaxValues_SaturatesWithoutThrowing()
    {
        Assert.Equal(decimal.MaxValue, SaturatingMath.Sum(Enumerable.Range(0, 100).Select(_ => decimal.MaxValue)));
    }
}
