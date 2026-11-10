using ArggonStores.Application.Billing.Monotributo;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoRollingIngresoMathTests
{
    [Fact]
    public void Net_SubtractsNc_AndFloorsAtZero()
    {
        Assert.Equal(7_000m, MonotributoRollingIngresoMath.NetIngresoBrutoArs(10_000m, 3_000m));
        Assert.Equal(0m, MonotributoRollingIngresoMath.NetIngresoBrutoArs(1_000m, 3_000m));
    }

    [Fact]
    public void CountMonthsOfHistory_SameDay_ClampsToOne()
    {
        var d = new DateOnly(2026, 1, 15);
        Assert.Equal(1m, MonotributoRollingIngresoMath.CountMonthsOfHistory(d, d));
    }

    [Fact]
    public void CountMonthsOfHistory_UsesExactFraction_NotWholeMonthFloor()
    {
        // 5 calendar months by old floor (Jan 15 → Jun 15) but exact days = 151
        // 151 / (365.25/12) ≈ 4.9637 — must NOT floor to 5.
        var months = MonotributoRollingIngresoMath.CountMonthsOfHistory(
            new DateOnly(2026, 1, 15), new DateOnly(2026, 6, 15));
        Assert.True(months < 5m, $"expected exact fraction < 5, got {months}");
        Assert.True(months > 4.9m, $"expected ~4.96, got {months}");
        Assert.Equal(
            decimal.Round(151m / MonotributoDefaults.MeanMonthDays, 6, MidpointRounding.AwayFromZero),
            decimal.Round(months, 6, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void Annualize_UsesExactMonthsAsDivisor()
    {
        var months = MonotributoRollingIngresoMath.CountMonthsOfHistory(
            new DateOnly(2026, 1, 15), new DateOnly(2026, 6, 15));
        var annualized = MonotributoRollingIngresoMath.Annualize(5_000_000m, months);
        // With floor=5 → 12_000_000; exact fraction yields slightly higher pace.
        Assert.True(annualized > 12_000_000m, $"exact fraction should inflate less conservatively than floor; got {annualized}");
    }

    [Fact]
    public void Annualize_WholeNumbersStillScale()
    {
        Assert.Equal(12_000_000m, MonotributoRollingIngresoMath.Annualize(1_000_000m, 1m));
        Assert.Equal(12_000_000m, MonotributoRollingIngresoMath.Annualize(12_000_000m, 12m));
    }
}
