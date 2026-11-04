using System.Globalization;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing;

/// <summary>
/// POS GMV helpers for band evaluation (sales-bands-proposal §2.1–§2.2 / #973 Slice 5).
/// Window is 90 full America/Argentina/Buenos_Aires calendar days ending yesterday (today excluded).
/// </summary>
public static class BandGmvMath
{
    public static readonly TimeZoneInfo Argentina =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>§2.1: Completed POS sale contributes Total; Voided contributes 0. No POS partial-refund rows today.</summary>
    public static decimal NetPosSaleContribution(SaleStatus status, decimal total) =>
        status == SaleStatus.Completed ? total : 0m;

    /// <summary>
    /// Half-open UTC range <c>[startUtc, endUtc)</c> covering <paramref name="windowDays"/> full ART dates
    /// ending the day before <paramref name="asOfUtc"/>'s ART calendar date (today excluded).
    /// </summary>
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

        // Half-open end = start of "today" ART so today's sales are excluded.
        var startUtc = ArtDateStartUtc(windowStartInclusive);
        var endUtc = ArtDateStartUtc(todayArt);
        return new BandGmvArtWindow(startUtc, endUtc, windowStartInclusive, windowEndInclusive, windowDays);
    }

    public static DateTime ArtDateStartUtc(DateOnly artDate)
    {
        var local = artDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, Argentina);
    }

    /// <summary>§2.2: (netSum / divisorDays) × 30, divisor clamped to [1, windowDays].</summary>
    public static decimal To30DayEquivalent(decimal netSumArs, int windowDays, int historyDays)
    {
        if (netSumArs <= 0m)
            return 0m;
        var divisor = Math.Clamp(historyDays, 1, Math.Max(1, windowDays));
        return decimal.Round(netSumArs / divisor * 30m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Full ART calendar days from store creation through yesterday ART (0 if created today ART).
    /// Used to gate band changes until 90 days of history.
    /// </summary>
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

    /// <summary>Legacy UTC rolling helper retained for tests; prefer <see cref="ResolveArtHistoryDays"/>.</summary>
    public static int ResolveHistoryDays(
        DateTime asOfUtc,
        DateTime periodStartUtc,
        DateTime storeCreatedAtUtc,
        int windowDays)
    {
        if (storeCreatedAtUtc <= periodStartUtc)
            return windowDays;
        var age = (int)Math.Floor((asOfUtc - storeCreatedAtUtc).TotalDays);
        return Math.Clamp(age, 1, windowDays);
    }

    public static bool AmountsMatch(decimal a, decimal b) =>
        decimal.Round(a, 2, MidpointRounding.AwayFromZero)
        == decimal.Round(b, 2, MidpointRounding.AwayFromZero);

    /// <summary>Stable MP amount-PUT idempotency key (Architect M1).</summary>
    public static string AmountPutIdempotencyKey(
        Guid storeId,
        string preapprovalId,
        decimal amountArs,
        Guid planId) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"preapproval-amount:{storeId:N}:{preapprovalId.Trim()}:{decimal.Round(amountArs, 2, MidpointRounding.AwayFromZero):0.00}:{planId:N}");
}

/// <param name="StartUtc">Inclusive UTC instant (ART midnight of WindowStart).</param>
/// <param name="EndUtc">Exclusive UTC instant (ART midnight of evaluation day).</param>
/// <param name="WindowStart">First ART calendar date included.</param>
/// <param name="WindowEnd">Last ART calendar date included (yesterday).</param>
public readonly record struct BandGmvArtWindow(
    DateTime StartUtc,
    DateTime EndUtc,
    DateOnly WindowStart,
    DateOnly WindowEnd,
    int WindowDays);
