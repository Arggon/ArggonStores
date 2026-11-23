namespace ArggonStores.Application.Billing.Monotributo;





public static class MonotributoArtCalendar
{
    public const string ArtTimeZoneId = MonotributoDefaults.ArtTimeZoneId;

    public static DateOnly TodayArt(DateTime utcNow)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(ArtTimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local);
    }







    public static (DateOnly FromInclusive, DateOnly ToInclusive) Rolling12MonthWindow(DateOnly evaluationArt)
    {
        var from = evaluationArt.AddMonths(-12).AddDays(1);
        return (from, evaluationArt);
    }
}
