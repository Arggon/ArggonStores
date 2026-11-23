using ArggonStores.Application.Sales;

namespace ArggonStores.Tests.Services;







public class SaleServiceSalesHistoryBoundsUnitTests
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    [Fact]
    public void ResolveSalesHistoryBounds_UtcMinus3Store_LateEveningLocalSaleStaysUnderItsLocalDay()
    {



        var fromDate = new DateTime(2026, 2, 3);
        var toDate = new DateTime(2026, 3, 5);
        var saleCreatedAtUtc = new DateTime(2026, 3, 6, 2, 30, 0, DateTimeKind.Utc);

        var (fromUtc, toUtcExclusive) = SaleService.ResolveSalesHistoryBounds(fromDate, toDate, BuenosAires);

        Assert.NotNull(BuenosAires);
        Assert.Equal(new DateTime(2026, 2, 3, 3, 0, 0, DateTimeKind.Utc), fromUtc);
        Assert.Equal(new DateTime(2026, 3, 6, 3, 0, 0, DateTimeKind.Utc), toUtcExclusive);
        Assert.True(fromUtc <= saleCreatedAtUtc && saleCreatedAtUtc < toUtcExclusive);
    }

    [Fact]
    public void ResolveSalesHistoryBounds_UtcMinus3Store_LocalMidnightBoundary_IncludedInItsOwnDayOnly()
    {



        var saleCreatedAtUtc = new DateTime(2026, 3, 5, 3, 0, 0, DateTimeKind.Utc);

        var (dayFrom, dayTo) = SaleService.ResolveSalesHistoryBounds(
            new DateTime(2026, 3, 5), new DateTime(2026, 3, 5), BuenosAires);
        var (_, previousTo) = SaleService.ResolveSalesHistoryBounds(
            new DateTime(2026, 2, 3), new DateTime(2026, 3, 4), BuenosAires);

        Assert.True(dayFrom <= saleCreatedAtUtc);
        Assert.True(saleCreatedAtUtc < dayTo);
        Assert.False(saleCreatedAtUtc < previousTo);
        Assert.Equal(dayFrom, previousTo);
    }

    [Fact]
    public void ResolveSalesHistoryBounds_NoTimezone_KeepsLegacyUtcDayExpansion()
    {
        var (fromUtc, toUtcExclusive) = SaleService.ResolveSalesHistoryBounds(
            new DateTime(2026, 3, 5), new DateTime(2026, 3, 5), storeTimeZone: null);

        Assert.Equal(new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc), fromUtc);
        Assert.Equal(new DateTime(2026, 3, 6, 0, 0, 0, DateTimeKind.Utc), toUtcExclusive);
    }

    [Fact]
    public void ResolveSalesHistoryBounds_WithTimezone_ExplicitUtcDesdePassesThrough_LocalHastaStillExpands()
    {
        var explicitUtc = new DateTime(2026, 3, 5, 12, 0, 0, DateTimeKind.Utc);

        var (fromUtc, toUtcExclusive) = SaleService.ResolveSalesHistoryBounds(
            explicitUtc, new DateTime(2026, 3, 5), BuenosAires);

        Assert.Equal(explicitUtc, fromUtc);
        Assert.Equal(DateTimeKind.Utc, fromUtc!.Value.Kind);
        Assert.Equal(new DateTime(2026, 3, 6, 3, 0, 0, DateTimeKind.Utc), toUtcExclusive);
    }

    [Fact]
    public void ResolveSalesHistoryBounds_OmittedBounds_StayUnfiltered()
    {
        var (fromUtc, toUtcExclusive) = SaleService.ResolveSalesHistoryBounds(null, null, BuenosAires);

        Assert.Null(fromUtc);
        Assert.Null(toUtcExclusive);

        var (onlyToFrom, _) = SaleService.ResolveSalesHistoryBounds(null, new DateTime(2026, 3, 5), BuenosAires);
        Assert.Null(onlyToFrom);

        var (_, onlyFromTo) = SaleService.ResolveSalesHistoryBounds(new DateTime(2026, 3, 5), null, BuenosAires);
        Assert.Null(onlyFromTo);
    }
}
