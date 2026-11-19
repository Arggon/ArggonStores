namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// ART business-date helpers for Factura C <c>CbteFch</c> (never MP settlement date).
/// Service window defaults to ±10 calendar days per Legal research (RG / ARCA manuals);
/// goods ±5 is reserved for a future goods path. Contador may tighten these later.
/// </summary>
public static class PlatformFacturaCBusinessDate
{
    public static readonly TimeZoneInfo Argentina =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Default allowed distance from ART "today" for service Factura C (Legal 2026-11-09).</summary>
    public const int DefaultServiceWindowDays = 10;

    /// <summary>ART calendar date for a UTC instant (midnight-crossing safe).</summary>
    public static DateOnly ToArtDate(DateTime utcInstant)
    {
        if (utcInstant.Kind != DateTimeKind.Utc)
            utcInstant = DateTime.SpecifyKind(utcInstant.ToUniversalTime(), DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcInstant, Argentina));
    }

    /// <summary>
    /// True when <paramref name="cbteFch"/> is within ±<paramref name="windowDays"/> of ART today.
    /// Never mutates the date — callers must refuse auto-issue outside the window (no backdating).
    /// </summary>
    public static bool IsWithinServiceWindow(
        DateOnly cbteFch,
        DateTime utcNow,
        int windowDays = DefaultServiceWindowDays)
    {
        if (windowDays < 0)
            throw new ArgumentOutOfRangeException(nameof(windowDays));
        var todayArt = ToArtDate(utcNow);
        var delta = Math.Abs(cbteFch.DayNumber - todayArt.DayNumber);
        return delta <= windowDays;
    }
}
