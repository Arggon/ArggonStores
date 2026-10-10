using System.Globalization;
using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class CashShiftsPageTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedOpenedAtBuenosAires = "01/08/2026 00:00";
    private const string FormattedClosedAtBuenosAires = "01/08/2026 09:00";
    private static readonly DateTime OpenedAtUtc =
        new(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ClosedAtUtc =
        new(2026, 8, 1, 12, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IQueryCacheService> _cache = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public CashShiftsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture));

        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<CashShiftSummary>>(
                new PaginatedResponse<CashShiftSummary>
                {
                    Items = new List<CashShiftSummary>
                    {
                        new()
                        {
                            Id = Guid.NewGuid(),
                            CashierName = "cajero",
                            Status = "Closed",
                            OpenedAt = OpenedAtUtc,
                            ClosedAt = ClosedAtUtc,
                        },
                    },
                    Page = 1,
                    PageSize = 20,
                    TotalCount = 1,
                }, false, false, null, false));
        Services.AddSingleton<ICashShiftService>(new CashShiftService(new Mock<IApiClient>().Object, _cache.Object));
    }

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<CashShifts>();

        cut.WaitForAssertion(() => Assert.Contains("cajero", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ListRow_RendersConvertedFormattedTimestamps_NotRawUtc()
    {
        var cut = Render<CashShifts>();

        cut.WaitForAssertion(() =>
            Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        Assert.Contains(FormattedClosedAtBuenosAires, cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void ListRow_FormatsWithListDateTimePattern_WithResolvedZone()
    {
        var cut = Render<CashShifts>();

        cut.WaitForAssertion(() => Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.ListDateTime,
                BuenosAires),
            Times.Exactly(2));
        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 12),
                DateTimeFormats.ListDateTime,
                BuenosAires),
            Times.Exactly(2));
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "01/08/2026 00:00")]
    [InlineData("UTC", "01/08/2026 03:00")]
    public void Renders_TimestampsInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = Render<CashShifts>();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }

    // ---- Pagination via shared PagerNav (task-issue-4) ---------------------
    // The desktop table footer shows the row-range counter and the mobile card
    // list the simple page counter; both variants render in the markup and CSS
    // picks per viewport, so bUnit asserts each via its stable data-testid.
    // Later Moq setups win over the constructor's catch-all, so per-page cache
    // responses are keyed on the cache key prefix built by CashShiftService
    // ("cash:shifts:{page}:20:...").

    private static CashShiftSummary MakeShift(int page) => new()
    {
        Id = Guid.NewGuid(),
        CashierName = $"Turno Página {page}",
        Status = "Closed",
        OpenedAt = OpenedAtUtc,
        ClosedAt = ClosedAtUtc,
    };

    private static PaginatedResponse<CashShiftSummary> ShiftsPage(int page, int totalPages) => new()
    {
        Items = new List<CashShiftSummary> { MakeShift(page) },
        Page = page,
        PageSize = 20,
        TotalCount = totalPages * 20,
    };

    private void SetupShiftsPage(int page, int totalPages)
    {
        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.Is<string>(k => k.StartsWith($"cash:shifts:{page}:20:", StringComparison.Ordinal)),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<CashShiftSummary>>(ShiftsPage(page, totalPages), false, false, null, false));
    }

    private void SetupDelayedShiftsPage(int page, TaskCompletionSource gate, int totalPages)
    {
        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.Is<string>(k => k.StartsWith($"cash:shifts:{page}:20:", StringComparison.Ordinal)),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await gate.Task;
                return new QueryResult<PaginatedResponse<CashShiftSummary>>(ShiftsPage(page, totalPages), false, false, null, false);
            });
    }

    private void VerifyShiftsFetchedForPage(int page, Times times) =>
        _cache.Verify(
            c => c.GetOrFetchAsync(
                It.Is<string>(k => k.StartsWith($"cash:shifts:{page}:20:", StringComparison.Ordinal)),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()),
            times);

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages_WithRangeCounterOnDesktop()
    {
        SetupShiftsPage(1, totalPages: 3);

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 1", cut.Markup));

        var desktop = cut.Find("nav[data-testid='cash-shifts-pagination-desktop']");
        Assert.Equal("paginación", desktop.GetAttribute("aria-label"));
        Assert.Contains("Mostrando 1 - 20 de 60", desktop.TextContent);

        var mobile = cut.Find("nav[data-testid='cash-shifts-pagination-mobile']");
        Assert.Contains("Mostrando página 1 de 3", mobile.TextContent);
    }

    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        SetupShiftsPage(1, totalPages: 1);

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 1", cut.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='cash-shifts-pagination-desktop']"));
        Assert.Empty(cut.FindAll("nav[data-testid='cash-shifts-pagination-mobile']"));
    }

    [Fact]
    public void SiguienteClick_RequestsPage2_AndUpdatesCounters()
    {
        SetupShiftsPage(1, totalPages: 3);
        SetupShiftsPage(2, totalPages: 3);

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 1", cut.Markup));

        cut.Find("nav[data-testid='cash-shifts-pagination-mobile'] button:last-child").Click();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 2", cut.Markup));

        VerifyShiftsFetchedForPage(2, Times.Once());
        Assert.Contains("Mostrando página 2 de 3", cut.Find("nav[data-testid='cash-shifts-pagination-mobile']").TextContent);
        Assert.Contains("Mostrando 21 - 40 de 60", cut.Find("nav[data-testid='cash-shifts-pagination-desktop']").TextContent);
    }

    [Fact]
    public void PagerButtons_DisabledAtBounds()
    {
        SetupShiftsPage(1, totalPages: 3);

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 1", cut.Markup));

        var buttons = cut.FindAll("nav[data-testid='cash-shifts-pagination-mobile'] button").ToList();
        Assert.True(buttons[0].IsDisabled());    // Anterior on page 1
        Assert.False(buttons[^1].IsDisabled());  // Siguiente enabled
    }

    [Fact]
    public void PagerButtons_DisabledAndNavAriaBusy_WhileTransitionInFlight()
    {
        var gate = new TaskCompletionSource();
        SetupShiftsPage(1, totalPages: 2);
        SetupDelayedShiftsPage(2, gate, totalPages: 2);

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 1", cut.Markup));

        cut.Find("nav[data-testid='cash-shifts-pagination-mobile'] button:last-child").Click();

        // Request in flight: nav announces busy, both controls disabled.
        cut.Render();
        var nav = cut.Find("nav[data-testid='cash-shifts-pagination-mobile']");
        Assert.Equal("true", nav.GetAttribute("aria-busy"));
        foreach (var button in nav.QuerySelectorAll("button"))
        {
            Assert.True(button.IsDisabled());
        }

        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Contains("Turno Página 2", cut.Markup));

        cut.Render();
        var doneNav = cut.Find("nav[data-testid='cash-shifts-pagination-mobile']");
        Assert.Equal("false", doneNav.GetAttribute("aria-busy"));
    }

    // ---- Load failure and filter changes (bug-cash-shifts-date-filter-500s) ----

    private static QueryResult<PaginatedResponse<CashShiftSummary>> SuccessResult(string cashierName) =>
        new(new PaginatedResponse<CashShiftSummary>
        {
            Items = new List<CashShiftSummary>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    CashierName = cashierName,
                    Status = "Closed",
                    OpenedAt = OpenedAtUtc,
                    ClosedAt = ClosedAtUtc,
                },
            },
            Page = 1,
            PageSize = 20,
            TotalCount = 1,
        }, false, false, null, false);

    private static QueryResult<PaginatedResponse<CashShiftSummary>> ErrorResult() =>
        new(default, false, true, "boom", false);

    private void SetupShiftsSequence(
        QueryResult<PaginatedResponse<CashShiftSummary>> first,
        QueryResult<PaginatedResponse<CashShiftSummary>> second) =>
        _cache
            .SetupSequence(c => c.GetOrFetchAsync(
                It.Is<string>(k => k.StartsWith("cash:shifts:1:20:", StringComparison.Ordinal)),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(first)
            .ReturnsAsync(second);

    [Fact]
    public void LoadFailure_SurfacesErrorState_InsteadOfAnEmptyList()
    {
        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.Is<string>(k => k.StartsWith("cash:shifts:", StringComparison.Ordinal)),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(ErrorResult());

        var cut = Render<CashShifts>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='cash-shifts-load-error']")));
        Assert.Empty(cut.FindAll("table"));
        Assert.Empty(cut.FindAll("nav[data-testid^='cash-shifts-pagination']"));
    }

    [Fact]
    public void FilterChange_Success_RendersTheFilteredRows()
    {
        SetupShiftsSequence(SuccessResult("Turno Inicial"), SuccessResult("Turno Filtrado"));

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Inicial", cut.Markup));

        cut.Find("input[type='date']").Change("2026-08-02");

        cut.WaitForAssertion(() => Assert.Contains("Turno Filtrado", cut.Markup));
        Assert.DoesNotContain("Turno Inicial", cut.Markup);
    }

    [Fact]
    public void FilterChange_Failure_ReplacesTheStaleRowsWithAnError()
    {
        SetupShiftsSequence(SuccessResult("Turno Inicial"), ErrorResult());

        var cut = Render<CashShifts>();
        cut.WaitForAssertion(() => Assert.Contains("Turno Inicial", cut.Markup));

        cut.Find("input[type='date']").Change("2026-08-02");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='cash-shifts-load-error']")));
        Assert.DoesNotContain("Turno Inicial", cut.Markup);
    }
}
