using System.Globalization;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing;





public static class BandGmvMath
{
    public static readonly TimeZoneInfo Argentina =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");


    public static decimal NetPosSaleContribution(SaleStatus status, decimal total) =>
        status == SaleStatus.Completed ? total : 0m;





    public static BandGmvArtWindow ResolveArtWindow(DateTime asOfUtc, int windowDays)
    {
        if (windowDays < 1)
            throw new ArgumentOutOfRangeException(nameof(windowDays));
        if (asOfUtc.Kind != DateTimeKind.Utc)
            asOfUtc = DateTime.SpecifyKind(asOfUtc.ToUniversalTime(), DateTimeKind.Utc);

        var asOfArt = TimeZoneInfo.ConvertTimeFromUtc(asOfUtc, Argentina);
        var todayArt = DateOnly.FromDateTime(asOfArt);
        var windowEndInclusive = todayArt.AddDays(-1);
        var windowStartInclusive = windowEndInclusive.AddDays(-(windowDays - 1));


        var startUtc = ArtDateStartUtc(windowStartInclusive);
        var endUtc = ArtDateStartUtc(todayArt);
        return new BandGmvArtWindow(startUtc, endUtc, windowStartInclusive, windowEndInclusive, windowDays);
    }

    public static DateTime ArtDateStartUtc(DateOnly artDate)
    {
        var local = artDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, Argentina);
    }


    public static decimal To30DayEquivalent(decimal netSumArs, int windowDays, int historyDays)
    {
        if (netSumArs <= 0m)
            return 0m;
        var divisor = Math.Clamp(historyDays, 1, Math.Max(1, windowDays));
        return decimal.Round(netSumArs / divisor * 30m, 2, MidpointRounding.AwayFromZero);
    }





    public static int ResolveArtHistoryDays(DateTime storeCreatedAtUtc, DateTime asOfUtc)
    {
        if (storeCreatedAtUtc.Kind != DateTimeKind.Utc)
            storeCreatedAtUtc = DateTime.SpecifyKind(storeCreatedAtUtc.ToUniversalTime(), DateTimeKind.Utc);
        if (asOfUtc.Kind != DateTimeKind.Utc)
            asOfUtc = DateTime.SpecifyKind(asOfUtc.ToUniversalTime(), DateTimeKind.Utc);

        var createdArt = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(storeCreatedAtUtc, Argentina));
        var yesterdayArt = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(asOfUtc, Argentina)).AddDays(-1);
        if (yesterdayArt < createdArt)
            return 0;
        return yesterdayArt.DayNumber - createdArt.DayNumber + 1;
    }

    public static bool AmountsMatch(decimal a, decimal b) =>
        decimal.Round(a, 2, MidpointRounding.AwayFromZero)
        == decimal.Round(b, 2, MidpointRounding.AwayFromZero);


    public static string AmountPutIdempotencyKey(
        Guid storeId,
        string preapprovalId,
        decimal amountArs,
        Guid planId) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"preapproval-amount:{storeId:N}:{preapprovalId.Trim()}:{decimal.Round(amountArs, 2, MidpointRounding.AwayFromZero):0.00}:{planId:N}");
}





public readonly record struct BandGmvArtWindow(
    DateTime StartUtc,
    DateTime EndUtc,
    DateOnly WindowStart,
    DateOnly WindowEnd,
    int WindowDays);
