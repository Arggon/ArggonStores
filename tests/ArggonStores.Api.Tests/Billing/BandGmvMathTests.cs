using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing;

public class BandGmvMathTests
{
    [Fact]
    public void NetPosSaleContribution_Completed_Adds_Voided_Zero()
    {
        Assert.Equal(1000m, BandGmvMath.NetPosSaleContribution(SaleStatus.Completed, 1000m));
        Assert.Equal(0m, BandGmvMath.NetPosSaleContribution(SaleStatus.Voided, 1000m));
        Assert.Equal(0m, BandGmvMath.NetPosSaleContribution(SaleStatus.PendingSync, 1000m));
    }

    [Fact]
    public void To30DayEquivalent_FullWindow_UsesDivisor90()
    {
        // sum 900_000 over 90 days → 300_000 / 30-day equivalent
        var gmv = BandGmvMath.To30DayEquivalent(900_000m, windowDays: 90, historyDays: 90);
        Assert.Equal(300_000m, gmv);
    }

    [Fact]
    public void To30DayEquivalent_ShortHistory_UsesAvailableDays()
    {
        // 10 days of history, sum 100_000 → (100000/10)*30 = 300_000
        var gmv = BandGmvMath.To30DayEquivalent(100_000m, windowDays: 90, historyDays: 10);
        Assert.Equal(300_000m, gmv);
    }

    [Fact]
    public void ResolveHistoryDays_StoreOlderThanWindow_ReturnsFullWindow()
    {
        var asOf = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var periodStart = asOf.AddDays(-90);
        var created = periodStart.AddDays(-10);
        Assert.Equal(90, BandGmvMath.ResolveHistoryDays(asOf, periodStart, created, 90));
    }

    [Fact]
    public void ResolveHistoryDays_NewStore_CapsToAge()
    {
        var asOf = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var periodStart = asOf.AddDays(-90);
        var created = asOf.AddDays(-15);
        Assert.Equal(15, BandGmvMath.ResolveHistoryDays(asOf, periodStart, created, 90));
    }

    [Fact]
    public void AmountsMatch_RoundsToTwoDecimals()
    {
        Assert.True(BandGmvMath.AmountsMatch(19999.001m, 19999.004m));
        Assert.False(BandGmvMath.AmountsMatch(19999m, 44999m));
    }
}
