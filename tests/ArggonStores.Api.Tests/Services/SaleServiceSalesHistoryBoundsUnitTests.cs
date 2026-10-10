using ArggonStores.Application.Sales;

namespace ArggonStores.Tests.Services;

// Unit pins for the sales-history filter bounds (spec
// sales-history-date-range-143): with a configured store timezone the picked
// Desde/Hasta calendar dates are store-local wall clock — Hasta expands to the
// whole local day, exclusive at the next local midnight — so a late-evening
// local sale stays under its local calendar day. Stores without a resolvable
// timezone keep the legacy UTC-day expansion.
public class SaleServiceSalesHistoryBoundsUnitTests
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires"); // fixed UTC-3, no DST

    [Fact]
    public void ResolveSalesHistoryBounds_UtcMinus3Store_LateEveningLocalSaleStaysUnderItsLocalDay()
    {
        // 2026-03-06 02:30 UTC is 23:30 of 2026-03-05 store-local. Under the
        // legacy UTC-day expansion this sale landed on the NEXT UTC day and
        // vanished when filtering Hasta = its local day — the bug this pins.
        var fromDate = new DateTime(2026, 2, 3); // Hasta-30, unqualified midnight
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
        // A sale at exactly local midnight 2026-03-05 00:00 (= 03:00 UTC) is
        // the first instant of the local day: included when filtering that day,
        // excluded when filtering the previous day (exclusive upper bound).
        var saleCreatedAtUtc = new DateTime(2026, 3, 5, 3, 0, 0, DateTimeKind.Utc);

        var (dayFrom, dayTo) = SaleService.ResolveSalesHistoryBounds(
            new DateTime(2026, 3, 5), new DateTime(2026, 3, 5), BuenosAires);
        var (_, previousTo) = SaleService.ResolveSalesHistoryBounds(
            new DateTime(2026, 2, 3), new DateTime(2026, 3, 4), BuenosAires);

        Assert.True(dayFrom <= saleCreatedAtUtc);           // inclusive lower bound
        Assert.True(saleCreatedAtUtc < dayTo);              // inside its own local day
        Assert.False(saleCreatedAtUtc < previousTo);        // outside the previous day
        Assert.Equal(dayFrom, previousTo);                  // contiguous days, no gap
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
