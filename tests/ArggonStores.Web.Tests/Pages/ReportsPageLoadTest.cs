using ArggonStores.Shared.Reports;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class ReportsPageLoadTest : BunitContext
{
    private readonly Mock<IReportService> _service = new();

    public ReportsPageLoadTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        Services.AddSingleton(auth.Object);
        var tz = new Mock<IDateTimeZoneService>();
        tz.Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo?>())).Returns("15/10/2026 09:00");
        Services.AddSingleton(tz.Object);
        Services.AddSingleton(_service.Object);
    }

    private static QueryResult<StoreReportResponse> Ok(int days)
    {
        var first = new DateOnly(2026, 10, 14);
        return QueryResult<StoreReportResponse>.FromCache(new()
        {
            From = first,
            To = first.AddDays(days - 1),
            TimeZone = "America/Argentina/Buenos_Aires",
            TotalSales = 100m * days,
            SaleCount = days,
            SalesByDay = Enumerable.Range(0, days).Select(i => new SalesByDayRow { Date = first.AddDays(i), SaleCount = 1, Total = 100m }).ToList(),
        });
    }

    private static QueryResult<StoreReportResponse> Failed() => QueryResult<StoreReportResponse>.FromError("Revisá el rango de fechas.");

    private void SetupLoads(params Task<QueryResult<StoreReportResponse>>[] loads)
    {
        var sequence = _service.SetupSequence(s => s.GetAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()));
        foreach (var load in loads)
        {
            sequence.Returns(load);
        }
    }

    private static int Rows(IRenderedComponent<Reports> cut) => cut.FindAll("[data-testid=reports-day-row]").Count;

    private IRenderedComponent<Reports> RenderAfterFirstLoad()
    {
        var cut = Render<Reports>();
        cut.WaitForAssertion(() => Assert.Equal(1, Rows(cut)));
        return cut;
    }

    private static void FailSecondLoad(IRenderedComponent<Reports> cut)
    {
        cut.Find("[data-testid=reports-preset-7]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=reports-load-error]")));
    }

    [Fact]
    public void ReloadAfterSuccess_KeepsTheReportWhileLoading()
    {
        var second = new TaskCompletionSource<QueryResult<StoreReportResponse>>();
        SetupLoads(Task.FromResult(Ok(1)), second.Task);
        var cut = RenderAfterFirstLoad();

        cut.Find("[data-testid=reports-preset-7]").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, Rows(cut)));
        Assert.Empty(cut.FindAll("svg.animate-spin"));
        Assert.Empty(cut.FindAll("[data-testid=reports-load-error]"));

        second.SetResult(Ok(2));
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut)));
    }

    [Fact]
    public void RetryAfterError_ShowsSpinnerWhileLoading()
    {
        var second = new TaskCompletionSource<QueryResult<StoreReportResponse>>();
        SetupLoads(Task.FromResult(Failed()), second.Task);
        var cut = Render<Reports>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=reports-load-error]")));

        cut.Find("[data-testid=reports-preset-7]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("svg.animate-spin")));
        Assert.Empty(cut.FindAll("[data-testid=reports-load-error]"));

        second.SetResult(Ok(2));
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut)));
    }

    [Fact]
    public void RetryAfterFailedReload_ShowsSpinnerWhileLoading()
    {
        var third = new TaskCompletionSource<QueryResult<StoreReportResponse>>();
        SetupLoads(Task.FromResult(Ok(1)), Task.FromResult(Failed()), third.Task);
        var cut = RenderAfterFirstLoad();
        FailSecondLoad(cut);

        cut.Find("[data-testid=reports-preset-30]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("svg.animate-spin")));
        Assert.Empty(cut.FindAll("[data-testid=reports-load-error]"));
        Assert.Equal(0, Rows(cut));
    }

    [Fact]
    public void OlderLoadFailsBeforeNewerLoadSucceeds_ShowsTheNewerReport()
    {
        var first = new TaskCompletionSource<QueryResult<StoreReportResponse>>();
        var second = new TaskCompletionSource<QueryResult<StoreReportResponse>>();
        SetupLoads(first.Task, second.Task);
        var cut = Render<Reports>();

        cut.Find("[data-testid=reports-preset-7]").Click();
        first.SetResult(Failed());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=reports-load-error]")));

        second.SetResult(Ok(2));

        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut)));
        Assert.Empty(cut.FindAll("[data-testid=reports-load-error]"));
    }
}
