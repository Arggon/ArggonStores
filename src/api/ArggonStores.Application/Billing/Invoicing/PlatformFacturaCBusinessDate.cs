namespace ArggonStores.Application.Billing.Invoicing;






public static class PlatformFacturaCBusinessDate
{
    public static readonly TimeZoneInfo Argentina =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");


    public const int DefaultServiceWindowDays = 10;


    public static DateOnly ToArtDate(DateTime utcInstant)
    {
        if (utcInstant.Kind != DateTimeKind.Utc)
            utcInstant = DateTime.SpecifyKind(utcInstant.ToUniversalTime(), DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcInstant, Argentina));
    }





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
