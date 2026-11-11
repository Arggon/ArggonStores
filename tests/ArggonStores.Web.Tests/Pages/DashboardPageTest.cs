using System.Globalization;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class DashboardPageTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedBuenosAires = "08/01/2026 00:00";
    private static readonly DateTimeOffset MovementCreatedAtUtc =
        new(2026, 8, 1, 3, 0, 0, TimeSpan.Zero);

    private readonly Mock<IDashboardService> _dashboardService;
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Mock<IStoreAccessState> _storeAccess = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public DashboardPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _authState.SetupGet(a => a.IsAuthenticated).Returns(true);
        _authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);
        Services.AddSingleton(_storeAccess.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.General, CultureInfo.InvariantCulture));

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
            new() { ProductName = "Plátanos", Type = "Inbound", Quantity = 20, UserName = "gerente", CreatedAt = MovementCreatedAtUtc },
        },
        StockByCategory = new List<CategoryStockDto>
        {
            new() { CategoryName = "Frutas", TotalStock = 50, Percentage = 60m },
            new() { CategoryName = "Lácteos", TotalStock = 30, Percentage = 40m },
        },
    };

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // task-dashboard-probe-401 (same guard pattern as PR #560): a direct
    // unauthenticated URL mounts this page before the layout guard redirects to
    // /login, and the authed stats probe could only ever answer 401. With no
    // session the boot probe is skipped.
    [Fact]
    public void UnauthenticatedBoot_SkipsStatsProbe_RendersLoadingState()
    {
        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.IsAuthenticated).Returns(false);
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        var cut = Render<Dashboard>();

        _dashboardService.Verify(
            s => s.GetStatsAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Contains("animate-spin", cut.Markup);
        Assert.DoesNotContain("Total SKU", cut.Markup);
    }

    // The authenticated boot is unaffected: the stats probe still runs exactly
    // once and the dashboard renders from its response.
    [Fact]
    public void AuthenticatedBoot_StillProbesStats_ExactlyOnce()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));

        _dashboardService.Verify(
            s => s.GetStatsAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void MovementsTable_RendersConvertedFormattedTimestamp_NotRawUtc()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains(FormattedBuenosAires, cut.Markup));

        Assert.DoesNotContain("08/01/2026 03:00", cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void Renders_MetricsFromMockedService()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));

        Assert.Contains("42", cut.Markup);
        Assert.Contains("$12.345,67", cut.Markup);
        Assert.Contains("3,5", cut.Markup);
        Assert.Contains("+2,5%", cut.Markup);
        Assert.Contains("Manzanas", cut.Markup);
        Assert.Contains("Leche", cut.Markup);
        Assert.Contains("Sin stock", cut.Markup);
        Assert.Contains("Stock bajo", cut.Markup);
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
        Assert.Equal(stats.CriticalStockAlerts.Count * 2, links.Count);
        foreach (var alert in stats.CriticalStockAlerts)
        {
            Assert.Contains(links, l => l.GetAttribute("href") == $"/inventory/products?productId={alert.ProductId}");
        }
    }

    // 973 S2b follow-up: the "Reabastecer" deep-link now lands on a suppressed
    // stock editor in read-only states, so the affordance is hidden (alerts stay).
    [Fact]
    public void RestockLinks_Hidden_WhenCatalogMutateDenied()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        var stats = MakeStats();
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(stats, false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Sin stock", cut.Markup));
        Assert.Contains("Manzanas", cut.Markup);
        Assert.DoesNotContain("Reabastecer", cut.Markup);
        Assert.DoesNotContain(cut.FindAll("a"), a => a.GetAttribute("href")?.Contains("productId=") == true);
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
        Assert.Empty(cut.FindAll("[data-testid='dashboard-load-error']"));
        Assert.Empty(cut.FindAll("[data-testid='dashboard-load-failed']"));
    }

    // bug-misleading-failure-states: a thrown service error used to leave the
    // spinner up forever (the old ServiceError_RendersWithoutError_AndShowsLoadingState
    // pinned exactly that). It now renders the honest recoverable error with
    // "Reintentar" re-running the load — never a spinner, never the dashboard.
    [Fact]
    public void StatsLoadThrows_ShowsErrorStateWithRetry_AndRetryRerunsLoadExactlyOnce()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='dashboard-load-error']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.Contains("Error de carga", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='dashboard-loading']"));
        Assert.DoesNotContain("Total SKU", cut.Markup);

        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));
        cut.Find("[data-testid='dashboard-retry']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));
        // Exactly the initial load + one explicit retry through LoadStatsAsync.
        _dashboardService.Verify(
            s => s.GetStatsAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void EmptyStats_ShowsEmptyPlaceholders()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(new DashboardStatsResponse(), false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("No hay alertas de stock", cut.Markup));
        Assert.DoesNotContain("Alertas críticas", cut.Markup);
        Assert.Contains("No hay movimientos recientes", cut.Markup);
        Assert.Contains("Sin datos", cut.Markup);
    }

    [Fact]
    public void EmptyAlerts_NoSectionHeader()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(new DashboardStatsResponse(), false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Alertas críticas", cut.Markup));
    }

    [Fact]
    public void LowStockBanner_UsesDesignTokenClasses_NotInlineStyles()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Stock bajo", cut.Markup));

        Assert.Contains("bg-warning-container", cut.Markup);
        Assert.Contains("text-on-warning-container", cut.Markup);
        Assert.Contains("shadow-card-soft", cut.Markup);
        Assert.DoesNotContain("#fef3c7", cut.Markup);
        Assert.DoesNotContain("#92400e", cut.Markup);
        Assert.DoesNotContain("rgba(26,111,255", cut.Markup);
    }

    [Fact]
    public void OnlyLowStock_SinStockGroupHidden()
    {
        var stats = new DashboardStatsResponse
        {
            TotalSkuCount = 42,
            InventoryValue = 12345.67m,
            TurnoverRate = 3.5m,
            TurnoverRateChange = 2.5m,
            CriticalStockAlerts = new List<CriticalStockAlertDto>
            {
                new() { ProductId = Guid.NewGuid(), Name = "Leche", Barcode = "222222", CategoryName = "Lácteos", CurrentStock = 5, MinStock = 10 },
            },
            RecentMovements = new List<RecentMovementDto>(),
            StockByCategory = new List<CategoryStockDto>(),
        };
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(stats, false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Stock bajo", cut.Markup));
        Assert.DoesNotContain("Sin stock", cut.Markup);
    }

    [Fact]
    public void OnlyEmptyStock_StockBajoGroupHidden()
    {
        var stats = new DashboardStatsResponse
        {
            TotalSkuCount = 42,
            InventoryValue = 12345.67m,
            TurnoverRate = 3.5m,
            TurnoverRateChange = 2.5m,
            CriticalStockAlerts = new List<CriticalStockAlertDto>
            {
                new() { ProductId = Guid.NewGuid(), Name = "Manzanas", Barcode = "111111", CategoryName = "Frutas", CurrentStock = 0, MinStock = 10 },
            },
            RecentMovements = new List<RecentMovementDto>(),
            StockByCategory = new List<CategoryStockDto>(),
        };
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<DashboardStatsResponse>(stats, false, false, null, false));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Sin stock", cut.Markup));
        Assert.DoesNotContain("Stock bajo", cut.Markup);
    }

    [Fact]
    public void SkuCard_DoesNotRenderHardcodedGrowthBadge()
    {
        // task-dashboard-hardcoded-metric-badge: the stats DTO carries no SKU
        // period-over-period change, so the card must not pretend one exists.
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));

        Assert.DoesNotContain("+12%", cut.Markup);
    }

    [Fact]
    public void InventoryValueCard_DoesNotRenderHardcodedStatusBadge()
    {
        // task-dashboard-stable-badge: the stats DTO carries no prior-period
        // inventory value (DashboardStatsQueryResult snapshots the current
        // stock value only), so no period-over-period trend exists to claim —
        // the card must not render a data-independent status badge.
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Valor del inventario", cut.Markup));

        Assert.DoesNotContain("Estable", cut.Markup);
    }

    [Fact]
    public void RotationValueAndChange_ShareOneDecimalPrecision_FromMockedStats()
    {
        // The QA triage reading was "Rotación 0.0 / +0.04%": value at one
        // decimal, change at the raw API precision. Both must render at the
        // same one-decimal rule — and a change that rounds to zero at that
        // precision shows no direction instead of a decorated fake signal.
        var stats = MakeStats() with { TurnoverRate = 2.34m, TurnoverRateChange = 0.04m };
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(stats));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Rotación", cut.Markup));

        Assert.Contains("2,3", cut.Markup);
        Assert.Contains("trending_flat", cut.Markup);
        Assert.DoesNotContain("+0,04%", cut.Markup);
        Assert.DoesNotContain("arrow_upward", cut.Markup);
    }

    [Fact]
    public void RotationChange_Negative_RendersSignedDownward()
    {
        var stats = MakeStats() with { TurnoverRate = 3.5m, TurnoverRateChange = -2.34m };
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(stats));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Rotación", cut.Markup));

        Assert.Contains("-2,3%", cut.Markup);
        Assert.Contains("arrow_downward", cut.Markup);
    }

    [Fact]
    public void RotationChange_Zero_RendersUnsignedNeutral()
    {
        var stats = MakeStats() with { TurnoverRateChange = 0m };
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(stats));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.Contains("Rotación", cut.Markup));

        // A zero change claims no direction: unsigned text, neutral badge.
        Assert.DoesNotContain("+0,0%", cut.Markup);
        Assert.Contains("trending_flat", cut.Markup);
        Assert.DoesNotContain("arrow_upward", cut.Markup);
        Assert.DoesNotContain("arrow_downward", cut.Markup);
    }

    // ---- Load state model (bug-misleading-failure-states) -------------------
    // Four states pinned: loading (spinner, never failure copy), failure on BOTH
    // channels (thrown exception and QueryResult.IsError — error copy +
    // "Reintentar" re-running the load, Times-exactly), and the loaded dashboard.
    // The old silent catch left the spinner up forever on any failure.

    [Fact]
    public void InitialLoad_InFlight_ShowsLoadingState_NotFailureCopy()
    {
        var gate = new TaskCompletionSource<QueryResult<DashboardStatsResponse>>();
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .Returns(gate.Task);

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='dashboard-loading']")));
        Assert.Empty(cut.FindAll("[data-testid='dashboard-load-error']"));
        Assert.Empty(cut.FindAll("[data-testid='dashboard-load-failed']"));
        Assert.DoesNotContain("Error de carga", cut.Markup);

        gate.SetResult(QueryResultFixtures.Success(MakeStats()));
        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='dashboard-loading']"));
    }

    [Fact]
    public void QueryResultFailure_ShowsFailedStateWithRetry_AndRetryRefetchesExactlyOnce()
    {
        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<DashboardStatsResponse>("boom"));

        var cut = Render<Dashboard>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='dashboard-load-failed']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='dashboard-loading']"));
        Assert.DoesNotContain("Total SKU", cut.Markup);

        _dashboardService
            .Setup(s => s.GetStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeStats()));
        cut.Find("[data-testid='dashboard-retry']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Total SKU", cut.Markup));
        // Exactly the initial load + one explicit retry through LoadStatsAsync.
        _dashboardService.Verify(
            s => s.GetStatsAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }
}
