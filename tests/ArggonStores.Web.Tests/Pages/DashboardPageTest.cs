using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class DashboardPageTest : BunitContext
{
    private readonly Mock<IDashboardService> _dashboardService;

    public DashboardPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _dashboardService = new Mock<IDashboardService>();
        Services.AddSingleton(_dashboardService.Object);
    }

    private static DashboardStatsResponse MakeStats() => new()
    {
        TotalSkuCount = 42,
        InventoryValue = 12345.67m,
        TurnoverRate = 3.5m,
        TurnoverRateChange = 2.5m,
        CriticalStockAlerts = new List<CriticalStockAlertDto>
        {
            new() { ProductId = Guid.NewGuid(), Name = "Manzanas", Barcode = "111111", CategoryName = "Frutas", CurrentStock = 0, MinStock = 10 },
            new() { ProductId = Guid.NewGuid(), Name = "Leche", Barcode = "222222", CategoryName = "Lácteos", CurrentStock = 5, MinStock = 10 },
        },
        RecentMovements = new List<RecentMovementDto>
        {
            new() { ProductName = "Plátanos", Type = "Inbound", Quantity = 20, UserName = "gerente", CreatedAt = DateTimeOffset.Now },
        },
        StockByCategory = new List<CategoryStockDto>
        {
            new() { CategoryName = "Frutas", TotalStock = 50, Percentage = 60m },
            new() { CategoryName = "Lácteos", TotalStock = 30, Percentage = 40m },
        },
    };

    [Fact]
    public void Renders_MetricsFromMockedService()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(MakeStats(), false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));

        Assert.Contains("42", cut.Markup);
        Assert.Contains("$12,345.67", cut.Markup);
        Assert.Contains("3.5", cut.Markup);
        Assert.Contains("+2.5%", cut.Markup);
        Assert.Contains("Manzanas", cut.Markup);
        Assert.Contains("Leche", cut.Markup);
        Assert.Contains("Sin Stock", cut.Markup);
        Assert.Contains("Stock Bajo", cut.Markup);
        Assert.Contains("Plátanos", cut.Markup);
        Assert.Contains("Inbound", cut.Markup);
        Assert.Contains("Frutas", cut.Markup);
    }

    [Fact]
    public void RestockLinks_CarryProductIdInHref()
    {
        var stats = MakeStats();
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(stats, false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Reabastecer", cut.Markup));

        var links = cut.FindAll("a").Where(a => a.TextContent.Trim() == "Reabastecer").ToList();
        Assert.Equal(stats.CriticalStockAlerts.Count, links.Count);
        for (var i = 0; i < links.Count; i++)
        {
            Assert.Equal($"/inventory/products?productId={stats.CriticalStockAlerts[i].ProductId}", links[i].GetAttribute("href"));
        }
    }

    [Fact]
    public void NoData_ShowsLoadingState()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<DashboardStatsResponse>.Loading());

        var cut = Render<Dashboard>();

        Assert.Contains("animate-spin", cut.Markup);
        Assert.DoesNotContain("Total SKU", cut.Markup);
    }

    [Fact]
    public void ServiceError_RendersWithoutError_AndShowsLoadingState()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("DB error"));

        var cut = Render<Dashboard>();

        Assert.Contains("animate-spin", cut.Markup);
        Assert.DoesNotContain("Total SKU", cut.Markup);
    }

    [Fact]
    public void EmptyStats_ShowsEmptyPlaceholders()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(new DashboardStatsResponse(), false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("No hay alertas críticas", cut.Markup));
        Assert.Contains("No hay movimientos recientes", cut.Markup);
        Assert.Contains("Sin datos", cut.Markup);
    }
}
