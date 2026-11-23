using ArggonStores.Application.Billing.Monotributo;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoArtCalendarTests
{
    [Fact]
    public void Rolling12MonthWindow_StartsDayAfterAnniversary()
    {
        var eval = new DateOnly(2026, 11, 9);
        var (from, to) = MonotributoArtCalendar.Rolling12MonthWindow(eval);
        Assert.Equal(new DateOnly(2025, 11, 10), from);
        Assert.Equal(eval, to);
    }

    [Fact]
    public void Rolling12MonthWindow_AnniversaryDay_ExcludesPriorYearSameDay()
    {


        var eval = new DateOnly(2026, 11, 9);
        var (from, to) = MonotributoArtCalendar.Rolling12MonthWindow(eval);
        Assert.True(new DateOnly(2025, 11, 9) < from);
        Assert.True(new DateOnly(2025, 11, 10) >= from && new DateOnly(2025, 11, 10) <= to);
        Assert.True(eval >= from && eval <= to);
    }

    [Theory]
    [InlineData("2026-11-10T00:00:00Z", "2026-11-09")]
    [InlineData("2026-11-10T02:59:59Z", "2026-11-09")]
    [InlineData("2026-11-10T03:00:00Z", "2026-11-10")]
    public void TodayArt_UtcToArtRollover(string utc, string expectedArt)
    {
        var art = MonotributoArtCalendar.TodayArt(DateTime.Parse(utc).ToUniversalTime());
        Assert.Equal(DateOnly.Parse(expectedArt), art);
    }
}
