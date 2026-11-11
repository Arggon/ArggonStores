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
        var gmv = BandGmvMath.To30DayEquivalent(900_000m, windowDays: 90, historyDays: 90);
        Assert.Equal(300_000m, gmv);
    }

    [Fact]
    public void To30DayEquivalent_ShortHistory_UsesAvailableDays()
    {
        var gmv = BandGmvMath.To30DayEquivalent(100_000m, windowDays: 90, historyDays: 10);
        Assert.Equal(300_000m, gmv);
    }

    [Fact]
    public void ResolveArtHistoryDays_StoreOlderThanWindow_CountsThroughYesterdayArt()
    {
        // asOf 2026-06-01 15:00 UTC = noon ART → yesterday ART = 2026-05-31
        var asOf = new DateTime(2026, 6, 1, 15, 0, 0, DateTimeKind.Utc);
        var created = new DateTime(2026, 3, 3, 15, 0, 0, DateTimeKind.Utc); // ART 2026-03-03
        // inclusive ART days 2026-03-03 .. 2026-05-31 = 90
        Assert.Equal(90, BandGmvMath.ResolveArtHistoryDays(created, asOf));
    }

    [Fact]
    public void ResolveArtHistoryDays_NewStore_CapsToAgeThroughYesterdayArt()
    {
        var asOf = new DateTime(2026, 6, 1, 15, 0, 0, DateTimeKind.Utc);
        var created = new DateTime(2026, 5, 17, 15, 0, 0, DateTimeKind.Utc); // ART 2026-05-17
        // inclusive ART days 2026-05-17 .. 2026-05-31 = 15
        Assert.Equal(15, BandGmvMath.ResolveArtHistoryDays(created, asOf));
    }

    [Fact]
    public void AmountsMatch_RoundsToTwoDecimals()
    {
        Assert.True(BandGmvMath.AmountsMatch(19999.001m, 19999.004m));
        Assert.False(BandGmvMath.AmountsMatch(19999m, 44999m));
    }

    [Fact]
    public void ResolveArtWindow_ExcludesToday_AndCovers90FullArtDays()
    {
        // 2026-06-15 15:00 UTC = 12:00 ART
        var asOf = new DateTime(2026, 6, 15, 15, 0, 0, DateTimeKind.Utc);
        var w = BandGmvMath.ResolveArtWindow(asOf, 90);
        Assert.Equal(new DateOnly(2026, 3, 17), w.WindowStart);
        Assert.Equal(new DateOnly(2026, 6, 14), w.WindowEnd);
        Assert.Equal(BandGmvMath.ArtDateStartUtc(new DateOnly(2026, 3, 17)), w.StartUtc);
        Assert.Equal(BandGmvMath.ArtDateStartUtc(new DateOnly(2026, 6, 15)), w.EndUtc);
    }

    [Theory]
    [InlineData(23, 59, 0)] // 20:59 ART = 23:59 UTC (ART=UTC-3)
    [InlineData(0, 0, 1)]   // 21:00 ART = 00:00 UTC next day
    [InlineData(2, 59, 1)]  // 23:59 ART = 02:59 UTC next day
    public void ResolveArtWindow_BucketsNearArtMidnight(int utcHour, int utcMin, int utcDayOffsetFrom14)
    {
        // Evaluation asOf = 2026-06-15 12:00 ART → window ends 2026-06-14 inclusive.
        var asOf = new DateTime(2026, 6, 15, 15, 0, 0, DateTimeKind.Utc);
        var w = BandGmvMath.ResolveArtWindow(asOf, 90);

        var saleUtc = new DateTime(2026, 6, 14 + utcDayOffsetFrom14, utcHour, utcMin, 0, DateTimeKind.Utc);
        var inWindow = saleUtc >= w.StartUtc && saleUtc < w.EndUtc;
        // 20:59 ART on 14th (23:59 UTC 14th) → in
        // 21:00 ART on 14th (00:00 UTC 15th) → still ART 14th → in
        // 23:59 ART on 14th (02:59 UTC 15th) → in
        Assert.True(inWindow);
    }

    [Fact]
    public void ResolveArtWindow_TodaySalesExcluded()
    {
        var asOf = new DateTime(2026, 6, 15, 15, 0, 0, DateTimeKind.Utc); // noon ART
        var w = BandGmvMath.ResolveArtWindow(asOf, 90);
        // 00:30 ART on evaluation day = 03:30 UTC
        var todaySale = new DateTime(2026, 6, 15, 3, 30, 0, DateTimeKind.Utc);
        Assert.False(todaySale >= w.StartUtc && todaySale < w.EndUtc);
        Assert.True(todaySale >= w.EndUtc);
    }

    [Fact]
    public void AmountPutIdempotencyKey_StablePerIntendedAmount()
    {
        var store = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var plan = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var a = BandGmvMath.AmountPutIdempotencyKey(store, "pre-1", 19999.00m, plan);
        var b = BandGmvMath.AmountPutIdempotencyKey(store, "pre-1", 19999.001m, plan);
        var c = BandGmvMath.AmountPutIdempotencyKey(store, "pre-1", 44999m, plan);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Contains("preapproval-amount:", a, StringComparison.Ordinal);
    }
}
