using ArggonStores.Shared.Reports;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class ReportsPageTest : BunitContext
{
    private readonly Mock<IReportService> _service = new();

    public ReportsPageTest()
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

    private static StoreReportResponse Sample() => new()
    {
        From = new DateOnly(2026, 10, 14),
        To = new DateOnly(2026, 10, 15),
        TimeZone = "America/Argentina/Buenos_Aires",
        TotalSales = 12345.5m,
        SaleCount = 3,
        AverageTicket = 4115.17m,
        CashSales = 10000m,
        CardSales = 2345.5m,
        SalesByDay = [new() { Date = new DateOnly(2026, 10, 14), SaleCount = 1, Total = 345.5m }, new() { Date = new DateOnly(2026, 10, 15), SaleCount = 2, Total = 12000m }],
        TopProducts = [new() { ProductName = "Yerba Mate Suave 1kg", Quantity = 2, Revenue = 9700m }],
        CashShifts = new() { ShiftCount = 1, TotalDifference = -50m, Shifts = [new() { CashierName = "Laura", OpenedAt = DateTime.UtcNow, ClosedAt = DateTime.UtcNow, ExpectedBalance = 1300m, ClosingBalance = 1250m, Difference = -50m }] },
        Stock = new() { ActiveProducts = 20, OutOfStock = 1, LowStock = 2, LowStockItems = [new() { ProductName = "Leche Entera 1L", Stock = 0, MinStock = 10 }] },
    };

    [Fact]
    public void RendersAllSections_InArgentineFormat()
    {
        _service.Setup(s => s.GetAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>())).ReturnsAsync(QueryResult<StoreReportResponse>.FromCache(Sample()));
        var cut = Render<Reports>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=reports-kpis]")));
        Assert.Contains("$12.345,50", cut.Markup);
        Assert.Equal(2, cut.FindAll("[data-testid=reports-day-row]").Count);
        Assert.Contains("Yerba Mate Suave 1kg", cut.Find("[data-testid=reports-top-products]").TextContent);
        Assert.Contains("Leche Entera 1L", cut.Find("[data-testid=reports-low-stock]").TextContent);
        Assert.Contains("-$50,00", cut.Find("[data-testid=reports-shifts]").TextContent);
    }

    [Fact]
    public void NoSales_ShowsVoseoEmptyCopy()
    {
        var empty = Sample();
        empty.SaleCount = 0; empty.TotalSales = 0; empty.TopProducts = []; empty.Stock.LowStockItems = [];
        _service.Setup(s => s.GetAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>())).ReturnsAsync(QueryResult<StoreReportResponse>.FromCache(empty));
        var cut = Render<Reports>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=reports-no-sales]")));
        Assert.Contains("No tenés productos con stock bajo.", cut.Markup);
    }

    [Fact]
    public void LoadError_ShowsError()
    {
        _service.Setup(s => s.GetAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>())).ReturnsAsync(QueryResult<StoreReportResponse>.FromError("Probá de nuevo en unos segundos."));
        var cut = Render<Reports>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=reports-load-error]")));
    }
}
