namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// ART calendar helpers for the #974 monotributo tripwire
/// (<see cref="MonotributoDefaults.ArtTimeZoneId"/>).
/// </summary>
public static class MonotributoArtCalendar
{
    public const string ArtTimeZoneId = MonotributoDefaults.ArtTimeZoneId;

    public static DateOnly TodayArt(DateTime utcNow)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ArtTimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local);
    }

    /// <summary>
    /// Rolling 12 calendar months ending on <paramref name="evaluationArt"/> inclusive:
    /// <c>[evaluationArt.AddMonths(-12).AddDays(1), evaluationArt]</c>.
    /// The +1 day avoids counting 13 same-day-of-month invoices on the anniversary
    /// (Finance + Reviewer + Data on #1255).
    /// </summary>
    public static (DateOnly FromInclusive, DateOnly ToInclusive) Rolling12MonthWindow(DateOnly evaluationArt)
    {
        var from = evaluationArt.AddMonths(-12).AddDays(1);
        return (from, evaluationArt);
    }
}
