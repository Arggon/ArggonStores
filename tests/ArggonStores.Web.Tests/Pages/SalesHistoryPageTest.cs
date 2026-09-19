using System.Globalization;
using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Pages;

public class SalesHistoryPageTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedBuenosAires = "01/08/2026 00:00";
    private static readonly DateTimeOffset SaleCreatedAtUtc =
        new(2026, 8, 1, 3, 0, 0, TimeSpan.Zero);

    private readonly Mock<ISaleService> _saleService = new();
    private readonly Mock<IReceiptPrintService> _receiptPrintService = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public SalesHistoryPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        // SalesHistory (task-replace-remaining-systemtimerstimer-debounces) resolves
        // the search-debounce clock from DI; every render of the page needs it.
        Services.AddSingleton(TimeProvider.System);

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        Services.AddSingleton(_receiptPrintService.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);
        // The card print path renders <Receipt>, which resolves these services
        // (same registrations as ReceiptComponentTest).
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);
        Services.AddSingleton(Mock.Of<IKeyboardShortcutService>());

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture));

        _saleService
            .Setup(s => s.GetSalesStatsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<SalesStatsResponse>(new SalesStatsResponse(), false, false, null, false));
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<SaleResponse>>(
                new PaginatedResponse<SaleResponse>
                {
                    Items = new List<SaleResponse>
                    {
                        new()
                        {
                            ReceiptNumber = "REC-001",
                            CashierName = "cajero",
                            Status = "Completed",
                            Total = 150m,
                            CreatedAt = SaleCreatedAtUtc,
                        },
                    },
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 1,
                }, false, false, null, false));
        Services.AddSingleton(_saleService.Object);
    }

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ListRow_RendersConvertedFormattedTimestamp_NotRawUtc()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() =>
            Assert.Contains(FormattedBuenosAires, cut.Markup));

        Assert.DoesNotContain("2026-08-01T00", cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void DetailModal_RendersConvertedFormattedTimestamp()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        cut.Find("tbody tr").Click();

        Assert.Contains("Detalle de Venta", cut.Markup);
        Assert.Contains(FormattedBuenosAires, cut.Markup);
        Assert.DoesNotContain("2026-08-01T00", cut.Markup);
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "01/08/2026 00:00")]
    [InlineData("UTC", "01/08/2026 03:00")]
    public void Renders_TimestampInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }

    [Theory]
    [InlineData("Cash", "Efectivo")]
    [InlineData("Card", "Tarjeta")]
    public void ListRow_RendersPaymentMethodBadge(string paymentMethod, string expectedLabel)
    {
        // Arrange
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<SaleResponse>>(
                new PaginatedResponse<SaleResponse>
                {
                    Items = new List<SaleResponse>
                    {
                        new()
                        {
                            ReceiptNumber = "REC-001",
                            CashierName = "cajero",
                            Status = "Completed",
                            Total = 150m,
                            CreatedAt = SaleCreatedAtUtc,
                            PaymentMethod = paymentMethod,
                        },
                    },
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 1,
                }, false, false, null, false));

        // Act
        var cut = Render<SalesHistory>();

        // Assert
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));
        Assert.Contains(expectedLabel, cut.Markup);
    }

    // Task-replace-remaining-systemtimerstimer-debounces: the search debounce is a
    // Task.Delay through the injected TimeProvider, so a FakeTimeProvider (registered
    // before render) makes the 500 ms quiet period fully deterministic — the same
    // pattern as StorefrontPageTest's DebouncedSearch tests.
    [Fact]
    public async Task DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        // Three rapid keystrokes: each must cancel the previous pending delay.
        var search = cut.Find("input[placeholder='Buscar por recibo o cajero...']");
        search.Input("r");
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        search.Input("re");
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        search.Input("rec");

        // 300 ms after the last keystroke the quiet period is not yet complete:
        // no load may have started for the final term.
        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        cut.Render();
        Assert.Equal(0, CountSalesCalls("rec"));

        // Completing the 500 ms quiet period fires exactly one load for the last
        // term. The delay continuation is asynchronous, so instead of polling the
        // mock on a wall clock (which lost the race under full-suite parallel load),
        // advance the fake clock and await the component's debounce task itself
        // (task-port-deterministic-debounce-seam-to-saleshistorypagetest, mirroring
        // the StorefrontPageTest pattern): RunDebouncedSearchLoadAsync only completes
        // after InvokeAsync(LoadData) has run, and the mocked service calls return
        // completed tasks, so both fetch invocations are recorded before it completes.
        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        // AwaitSeam bounds the await so CPU starvation fails the test instead of
        // hanging the whole runner (task-bound-debounce-seam-await-under-load) —
        // this very test was one of the two hangs PR #467 captured.
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        Assert.Equal(1, CountSalesCalls("rec"));
    }

    // Task-replace-remaining-systemtimerstimer-debounces: disposing mid-debounce
    // cancels the pending delay (linked to disposeCts), so advancing the clock
    // afterwards must neither fetch nor throw — the debounce task observes
    // cancellation and exits silently.
    [Fact]
    public async Task DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        cut.Find("input[placeholder='Buscar por recibo o cajero...']").Input("rec");
        // Dispose before the quiet period completes; the pending delay must cancel.
        // Disposed directly on the component (cut.Dispose tears down the renderer)
        // so the page's IDisposable.Dispose is what runs here.
        cut.Instance.Dispose();
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));

        // Harden against the async-continuation race (same rationale as the rapid
        // keystrokes test): await the debounce task to quiescence instead of a bare
        // Task.Yield. RunDebouncedSearchLoadAsync swallows the expected
        // OperationCanceledException, so this completes normally whether the delay
        // was cancelled or (regression) allowed to run.
        var debounceTask = await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        Assert.True(debounceTask.IsCompleted);
        Assert.Equal(0, CountSalesCalls("rec"));
    }

    // ---- Mobile layout (task-issue-16) ------------------------------------
    // The page renders BOTH variants in the markup and lets CSS pick per
    // viewport: the desktop table sits in a "hidden lg:block" wrapper and the
    // mobile card list in a "block lg:hidden" wrapper (the same pattern as the
    // Inventory table, spec-inventory-table-mobile-058). bUnit cannot emulate
    // viewports, so the tests assert the variants exist and each renders the
    // required content/behavior.

    private IRenderedComponent<SalesHistory> RenderWithSale()
    {
        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));
        return cut;
    }

    private static IElement MobileCardList(IRenderedComponent<SalesHistory> cut) =>
        cut.Find(".block.lg\\:hidden");

    [Fact]
    public void MobileLayout_DesktopTableAndMobileCardList_BothVariantsRender()
    {
        var cut = RenderWithSale();

        // Desktop variant: table inside a lg-only wrapper.
        Assert.Contains("hidden lg:block", cut.Markup);
        Assert.Contains("<table", cut.Markup);

        // Mobile variant: card list, rendered per sale.
        var cards = MobileCardList(cut).QuerySelectorAll(".cursor-pointer");
        Assert.NotEmpty(cards);

        // Same sale is reachable from both variants.
        Assert.Equal(2, cut.FindAll(".cursor-pointer").Count(e => e.TextContent.Contains("REC-001")));
    }

    [Fact]
    public void MobileCard_RendersReceiptCashierStatusPaymentTotalDate()
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<SaleResponse>>(
                new PaginatedResponse<SaleResponse>
                {
                    Items = new List<SaleResponse>
                    {
                        new()
                        {
                            ReceiptNumber = "REC-001",
                            CashierName = "cajero",
                            Status = "Completed",
                            PaymentMethod = "Cash",
                            Total = 150m,
                            CreatedAt = SaleCreatedAtUtc,
                        },
                    },
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 1,
                }, false, false, null, false));

        var cut = RenderWithSale();
        var card = MobileCardList(cut).QuerySelector(".cursor-pointer");

        Assert.Contains("REC-001", card!.TextContent);
        Assert.Contains("cajero", card.TextContent);
        Assert.Contains("Completada", card.TextContent);   // status badge
        Assert.Contains("Efectivo", card.TextContent);      // payment method badge (default Cash)
        Assert.Contains("150", card.TextContent);           // total
        Assert.Contains(FormattedBuenosAires, card.TextContent); // date
    }

    [Fact]
    public void MobileCard_TapOpensSaleDetailModal()
    {
        var cut = RenderWithSale();

        MobileCardList(cut).QuerySelector(".cursor-pointer")!.Click();

        Assert.Contains("Detalle de Venta", cut.Markup);
    }

    [Fact]
    public void MobileCard_ActionButtons_StopPropagation_NoDetailModal()
    {
        var cut = RenderWithSale();
        var card = MobileCardList(cut).QuerySelector(".cursor-pointer")!;

        // The actions row stops propagation: tapping print must not bubble to
        // the card's tap-to-open detail modal handler.
        card.QuerySelector("button[title='Reimprimir recibo']")!.Click();

        Assert.DoesNotContain("Detalle de Venta", cut.Markup);
    }

    [Fact]
    public void MobileCard_VoidedSale_NoActionButtons_ReducedOpacity_StrikethroughTotal()
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<SaleResponse>>(
                new PaginatedResponse<SaleResponse>
                {
                    Items = new List<SaleResponse>
                    {
                        new()
                        {
                            ReceiptNumber = "REC-001",
                            CashierName = "cajero",
                            Status = "Voided",
                            Total = 150m,
                            CreatedAt = SaleCreatedAtUtc,
                        },
                    },
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 1,
                }, false, false, null, false));

        var cut = RenderWithSale();
        var card = MobileCardList(cut).QuerySelector(".cursor-pointer")!;

        Assert.Contains("Anulada", card.TextContent);                                 // status badge
        Assert.Empty(card.QuerySelectorAll("button"));                                // no print/void actions
        Assert.Contains("opacity-60", card.ClassName);                                // reduced opacity
        var total = card.QuerySelector(".font-bold")!;
        Assert.Contains("line-through", total.ClassName);                             // strikethrough total
    }

    // Number of GetSalesAsync invocations carrying an exact search term.
    private int CountSalesCalls(string searchTerm) =>
        _saleService.Invocations.Count(i =>
            i.Method.Name == nameof(ISaleService.GetSalesAsync)
            && Equals(i.Arguments[2], searchTerm));

    // ---- Pagination via shared PagerNav (task-issue-4) ---------------------
    // The desktop table and the mobile card list each host their own PagerNav
    // instance (both rendered; CSS picks per viewport), asserted via their
    // stable data-testids. PageSize is 10 on this page.

    private static SaleResponse MakeSale(int page) => new()
    {
        ReceiptNumber = $"REC-P{page}",
        CashierName = "cajero",
        Status = "Completed",
        Total = 150m,
        CreatedAt = SaleCreatedAtUtc,
    };

    private void SetupSalesPage(int page, int totalPages)
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<SaleResponse>>(
                new PaginatedResponse<SaleResponse>
                {
                    Items = new List<SaleResponse> { MakeSale(page) },
                    Page = page,
                    PageSize = 10,
                    TotalCount = totalPages * 10,
                }, false, false, null, false));
    }

    private void SetupDelayedSalesPage(int page, TaskCompletionSource gate, int totalPages)
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await gate.Task;
                return new QueryResult<PaginatedResponse<SaleResponse>>(
                    new PaginatedResponse<SaleResponse>
                    {
                        Items = new List<SaleResponse> { MakeSale(page) },
                        Page = page,
                        PageSize = 10,
                        TotalCount = totalPages * 10,
                    }, false, false, null, false);
            });
    }

    private void VerifySalesCalledWithPage(int page, Times times) =>
        _saleService.Verify(
            s => s.GetSalesAsync(page, It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            times);

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages()
    {
        SetupSalesPage(1, totalPages: 3);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-P1", cut.Markup));

        var desktop = cut.Find("nav[data-testid='sales-history-pagination-desktop']");
        Assert.Equal("paginación", desktop.GetAttribute("aria-label"));
        Assert.Contains("Mostrando página 1 de 3", desktop.TextContent);

        var mobile = cut.Find("nav[data-testid='sales-history-pagination-mobile']");
        Assert.Contains("Mostrando página 1 de 3", mobile.TextContent);
    }

    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        SetupSalesPage(1, totalPages: 1);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-P1", cut.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='sales-history-pagination-desktop']"));
        Assert.Empty(cut.FindAll("nav[data-testid='sales-history-pagination-mobile']"));
    }

    [Fact]
    public void SiguienteClick_RequestsPage2_AndUpdatesCounter()
    {
        SetupSalesPage(1, totalPages: 3);
        SetupSalesPage(2, totalPages: 3);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-P1", cut.Markup));

        cut.Find("nav[data-testid='sales-history-pagination-mobile'] button:last-child").Click();
        cut.WaitForAssertion(() => Assert.Contains("REC-P2", cut.Markup));

        VerifySalesCalledWithPage(2, Times.Once());
        Assert.Contains("Mostrando página 2 de 3", cut.Find("nav[data-testid='sales-history-pagination-mobile']").TextContent);
    }

    [Fact]
    public void PagerButtons_DisabledAtBounds()
    {
        SetupSalesPage(1, totalPages: 3);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-P1", cut.Markup));

        var buttons = cut.FindAll("nav[data-testid='sales-history-pagination-mobile'] button").ToList();
        Assert.True(buttons[0].IsDisabled());    // Anterior on page 1
        Assert.False(buttons[^1].IsDisabled());  // Siguiente enabled
    }

    [Fact]
    public void PagerButtons_DisabledAndNavAriaBusy_WhileTransitionInFlight_SecondClickGated()
    {
        var gate = new TaskCompletionSource();
        SetupSalesPage(1, totalPages: 2);
        SetupDelayedSalesPage(2, gate, totalPages: 2);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-P1", cut.Markup));

        var siguiente = cut.Find("nav[data-testid='sales-history-pagination-mobile'] button:last-child");
        siguiente.Click();

        // Request in flight: nav announces busy, both controls disabled. The
        // host owns request gating, so the (visually disabled, still wired)
        // button accepts a second click that must NOT fire a second request.
        cut.Render();
        var nav = cut.Find("nav[data-testid='sales-history-pagination-mobile']");
        Assert.Equal("true", nav.GetAttribute("aria-busy"));
        foreach (var button in nav.QuerySelectorAll("button"))
        {
            Assert.True(button.IsDisabled());
        }

        siguiente.Click();
        VerifySalesCalledWithPage(2, Times.Once());

        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Contains("REC-P2", cut.Markup));

        cut.Render();
        Assert.Equal("false", cut.Find("nav[data-testid='sales-history-pagination-mobile']").GetAttribute("aria-busy"));
    }
}
