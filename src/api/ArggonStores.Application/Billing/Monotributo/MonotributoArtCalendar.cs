namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// ART calendar helpers for the #974 monotributo tripwire
/// (America/Argentina/Buenos_Aires — same IANA id as <c>SubscriptionConstancia.ArtTimeZoneId</c>).
/// </summary>
public static class MonotributoArtCalendar
{
    public const string ArtTimeZoneId = "America/Argentina/Buenos_Aires";

    public static DateOnly TodayArt(DateTime utcNow)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ArtTimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local);
    }

    /// <summary>
    /// Rolling 12 calendar months ending on <paramref name="evaluationArt"/> inclusive:
    /// <c>[evaluationArt.AddMonths(-12), evaluationArt]</c> (Finance docs/billing/monotributo-tripwire.md §3.3).
    /// </summary>
    public static (DateOnly FromInclusive, DateOnly ToInclusive) Rolling12MonthWindow(DateOnly evaluationArt)
    {
        var from = evaluationArt.AddMonths(-12);
        return (from, evaluationArt);
    }
}
