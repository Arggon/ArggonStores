using System.Globalization;
using System.Net.Http;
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
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();
    private readonly Mock<IStoreAccessState> _storeAccess = new();
    private readonly Guid _storeId = Guid.NewGuid();

    private KeyBinding? _escapeBinding;
    private int _escapePriority;
    private Func<bool>? _escapeCanExecute;
    private Func<KeyboardEventArgs, Task>? _escapeHandler;

    public SalesHistoryPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        // SalesHistory (task-replace-remaining-systemtimerstimer-debounces) resolves
        // the search-debounce clock from DI; every render of the page needs it.
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(TimeProvider.System);

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        Services.AddSingleton(_receiptPrintService.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);
        // 973 S2b follow-up: void is a PosSale write; default full caps.
        _storeAccess.SetupGet(a => a.CanCreatePosSale).Returns(true);
        Services.AddSingleton(_storeAccess.Object);
        // The card print path renders <Receipt>, which resolves these services
        // (same registrations as ReceiptComponentTest).
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);
        _shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .Callback<KeyBinding, Func<KeyboardEventArgs, Task>, int, Func<bool>>(
                (binding, handler, priority, canExecute) =>
                {
                    if (binding.Key != "Escape") return;
                    _escapeBinding = binding;
                    _escapeHandler = handler;
                    _escapePriority = priority;
                    _escapeCanExecute = canExecute;
                })
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(_shortcuts.Object);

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

    // 973 S2b follow-up: no void affordance when POS create is denied.
    [Fact]
    public void PosDenied_HidesVoidActions_KeepsReprint()
    {
        _storeAccess.SetupGet(a => a.CanCreatePosSale).Returns(false);

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));
        Assert.DoesNotContain("Anular", cut.Markup);
        Assert.NotEmpty(cut.FindAll("[data-testid='sale-reprint-button']"));

        // The third hide site: the sale-detail modal must not offer "Anular venta".
        cut.Find("tbody tr").Click();
        cut.WaitForAssertion(() => Assert.Contains("Cambio", cut.Markup));
        Assert.DoesNotContain("Anular venta", cut.Markup);
    }

    [Fact]
    public void PosAllowed_ShowsVoidActions()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("Anular", cut.Markup));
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
    public void DateFilters_AssociatedVisibleLabels()
    {
        // bug-missing-accessible-names-and-labels: the "Desde:"/"Hasta:" captions are the
        // visible accessible names of the date inputs; for/id keeps them associated
        // (axe label rule).
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        Assert.Equal("sales-history-from", cut.Find("#sales-history-from").GetAttribute("id"));
        Assert.Equal("sales-history-to", cut.Find("#sales-history-to").GetAttribute("id"));
        Assert.Equal("Desde:", cut.Find("label[for='sales-history-from']").TextContent);
        Assert.Equal("Hasta:", cut.Find("label[for='sales-history-to']").TextContent);
    }

    // ---- Date-range contract (spec-sales-history-date-range-143) -----------
    // Desde/Hasta are INCLUSIVE bounds, day-granular on Hasta: the client sends
    // the picked date at midnight as-is and the API expands Hasta to
    // CreatedAt < toDate.Date.AddDays(1). The client must never pre-add a day
    // (the old default Today+1 showed tomorrow in the input and widened every
    // default query to include it). These tests pin the default and the exact
    // bound handed to the sales query. The Verify expressions are written
    // inline — Moq matchers (It.IsAny) only bind when used directly inside the
    // Verify lambda, never when passed through a helper.

    [Fact]
    public void DateRange_Defaults_Desde30DaysAgoHastaToday_AndInitialLoadSendsExactBounds()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        // The inputs read naturally: Hasta is today, never a future date.
        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd"),
            cut.Find("#sales-history-to").GetAttribute("value"));
        Assert.Equal(DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"),
            cut.Find("#sales-history-from").GetAttribute("value"));

        // The default query carries today's midnight as the inclusive Hasta
        // bound — today's sales are included without a tomorrow value.
        _saleService.Verify(s => s.GetSalesAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                DateTime.Today.AddDays(-30), DateTime.Today,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }

    [Fact]
    public void DateRange_PickedHasta_SendsPickedMidnightExactly_NeverPreAddedDay()
    {
        // Scope every verification below to the change-triggered load: the
        // initial default load is drained and cleared, so a calendar-date
        // collision between Today+1 and the picked date can never flake.
        var cut = RenderWithSale();
        _saleService.Invocations.Clear();

        cut.Find("#sales-history-to").Change("2026-08-15");

        // The exact bound sent is the picked date at midnight, untouched.
        cut.WaitForAssertion(() => _saleService.Verify(s => s.GetSalesAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), new DateTime(2026, 8, 15, 0, 0, 0),
                It.IsAny<CancellationToken>()),
            Times.Once()));

        // A regression that pre-adds a day (old inclusive-by-tomorrow hack)
        // would hand the query 2026-08-16 — that must never happen.
        _saleService.Verify(s => s.GetSalesAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), new DateTime(2026, 8, 16, 0, 0, 0),
                It.IsAny<CancellationToken>()),
            Times.Never());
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

        Assert.Contains("Detalle de venta", cut.Markup);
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
        // Each keystroke waits for DELIVERY (the seam reference is reassigned
        // synchronously inside the handler) before touching the fake clock: under
        // full-suite load bUnit can post the handler, and advancing before it runs
        // shifts the quiet period past the test's advances (the live-dumped stall in
        // bug-webtests-full-suite-flakes-under-load).
        var search = cut.Find("input[placeholder='Buscar por recibo o cajero...']");
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("r"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: cut.Instance.SearchDebounceTaskForTests);
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("re"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: seam);
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("rec"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: seam);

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
        await seam.AwaitSeam();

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

        // Deliver the keystroke (seam rescheduled) before disposing, so a late
        // posted handler cannot race the disposal's cancellation
        // (bug-webtests-full-suite-flakes-under-load).
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("input[placeholder='Buscar por recibo o cajero...']").Input("rec"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: cut.Instance.SearchDebounceTaskForTests);
        // Dispose before the quiet period completes; the pending delay must cancel.
        // Disposed directly on the component (cut.Dispose tears down the renderer)
        // so the page's IAsyncDisposable.DisposeAsync is what runs here.
        await cut.Instance.DisposeAsync();
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));

        // Harden against the async-continuation race (same rationale as the rapid
        // keystrokes test): await the debounce task to quiescence instead of a bare
        // Task.Yield. RunDebouncedSearchLoadAsync swallows the expected
        // OperationCanceledException, so this completes normally whether the delay
        // was cancelled or (regression) allowed to run.
        var debounceTask = await seam.AwaitSeam();

        Assert.True(debounceTask.IsCompleted);
        Assert.Equal(0, CountSalesCalls("rec"));
    }

    // ---- KPI stat-card hover affordance (bug-manager-kpi-cards-pop-on-hover-inventario-pedidos-ventas)
    // The stat cards are display-only, so they render the plain Card class set
    // (shadow-card + transition) — never the opt-in hover pop (lift + spring
    // shadow) that signals interactivity.

    private static void AssertNoHoverPop(IElement card)
    {
        Assert.Contains("shadow-card", card.ClassName);
        Assert.Contains("transition-all duration-200", card.ClassName);
        Assert.DoesNotContain("card-spring", card.ClassName);
        Assert.DoesNotContain("hover:-translate-y-0.5", card.ClassName);
        Assert.DoesNotContain("hover:shadow-card-hover", card.ClassName);
    }

    [Fact]
    public void StatCards_RenderWithoutHoverPopAffordance()
    {
        // The stats grid (the page's only xl:grid-cols-3 container) renders once
        // the stats load settles; its three direct children are the stat cards.
        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("div.grid.xl\\:grid-cols-3")));

        var statGrid = cut.Find("div.grid.xl\\:grid-cols-3");
        Assert.Equal(3, statGrid.Children.Count);
        foreach (var card in statGrid.Children)
        {
            AssertNoHoverPop(card);
        }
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

        Assert.Contains("Detalle de venta", cut.Markup);
    }

    [Fact]
    public void MobileCard_ActionButtons_StopPropagation_NoDetailModal()
    {
        var cut = RenderWithSale();
        var card = MobileCardList(cut).QuerySelector(".cursor-pointer")!;

        // The actions row stops propagation: tapping print must not bubble to
        // the card's tap-to-open detail modal handler.
        card.QuerySelector("button[title='Reimprimir recibo']")!.Click();

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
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

    // ---- Keyboard path to the sale detail (bug-manager-mouse-only-interactive-elements)
    // The desktop row and the mobile card were mouse-only (click handlers, no
    // tabindex, no key handling). Both are focusable containers now — the row keeps
    // its table semantics (tabindex only), the card is a div and takes role="button"
    // — and Enter/Space must open the same detail modal a click/tap opens. The
    // reprint/void buttons stop keydown propagation at the actions wrapper, so
    // activating them with Enter must not also open the modal.

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void DesktopRow_Focusable_AndEnterSpaceActivation_OpensSaleDetailModal(string key)
    {
        var cut = RenderWithSale();

        Assert.Equal("0", DesktopListRow(cut).GetAttribute("tabindex"));

        // Find+dispatch on the renderer's sync context (bUnit guidance): a queued
        // re-render invalidates handler ids captured before it, so the element is
        // found at dispatch time.
        cut.InvokeAsync(() => DesktopListRow(cut).KeyDown(key));

        Assert.Contains("Detalle de venta", cut.Markup);
    }

    [Fact]
    public void DesktopRow_NonActivationKey_DoesNotOpenSaleDetailModal()
    {
        var cut = RenderWithSale();

        cut.InvokeAsync(() => DesktopListRow(cut).KeyDown("ArrowDown"));

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }

    [Fact]
    public void DesktopRow_ActionCell_KeyDown_DoesNotBubbleToRowOpenDetails()
    {
        var cut = RenderWithSale();

        // The actions cell owns the keydown stopPropagation (it keeps Enter on the
        // reprint/void buttons from also opening the modal), so the keydown is
        // dispatched on the cell itself — the buttons inside have no keydown
        // handler of their own for bUnit to dispatch on.
        cut.InvokeAsync(() => DesktopListRow(cut).QuerySelectorAll("td").Last().KeyDown("Enter"));

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void MobileCard_Focusable_AndEnterSpaceActivation_OpensSaleDetailModal(string key)
    {
        var cut = RenderWithSale();

        var card = MobileCardList(cut).QuerySelector(".cursor-pointer")!;
        Assert.Equal("0", card.GetAttribute("tabindex"));
        Assert.Equal("button", card.GetAttribute("role"));

        // Find+dispatch on the renderer's sync context (bUnit guidance, same
        // rationale as the desktop-row tests).
        cut.InvokeAsync(() => MobileCardList(cut).QuerySelector(".cursor-pointer")!.KeyDown(key));

        Assert.Contains("Detalle de venta", cut.Markup);
    }

    [Fact]
    public void MobileCard_NonActivationKey_DoesNotOpenSaleDetailModal()
    {
        var cut = RenderWithSale();

        cut.InvokeAsync(() => MobileCardList(cut).QuerySelector(".cursor-pointer")!.KeyDown("ArrowDown"));

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }

    [Fact]
    public void MobileCard_ActionRow_KeyDown_DoesNotBubbleToCardOpenDetails()
    {
        var cut = RenderWithSale();

        // The actions row owns the keydown stopPropagation (it keeps Enter on the
        // reprint/void buttons from also opening the modal), so the keydown is
        // dispatched on the row itself — the buttons inside have no keydown
        // handler of their own for bUnit to dispatch on.
        cut.InvokeAsync(() => MobileCardList(cut).QuerySelector(".cursor-pointer")!
            .QuerySelector(".items-center.gap-2")!.KeyDown("Enter"));

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }

    // ---- Sale detail modal + reprint: products come from the detail endpoint ----
    // bug-sales-history-detail-modal-missing-items: the paginated list payload
    // omits Items (bounded payload), so the modal's product table and the thermal
    // reprint must resolve the items-included sale through GET /api/sales/{id}.
    // The list rows below therefore carry EMPTY Items on purpose.

    private static SaleResponse MakeListRowSale(Guid id) => new()
    {
        Id = id,
        ReceiptNumber = "REC-001",
        CashierName = "cajero",
        Status = "Completed",
        Total = 130m,
        CreatedAt = SaleCreatedAtUtc,
        Items = new List<SaleItemResponse>(),
    };

    private static SaleResponse MakeDetailSale(Guid id) => new()
    {
        Id = id,
        ReceiptNumber = "REC-001",
        CashierName = "cajero",
        Status = "Completed",
        SubTotal = 130m,
        TaxTotal = 0m,
        Total = 130m,
        CreatedAt = SaleCreatedAtUtc,
        Items = new List<SaleItemResponse>
        {
            new() { ProductName = "Manzana", Quantity = 2m, UnitPrice = 15m, LineTotal = 30m },
            new() { ProductName = "Queso", Quantity = 0.5m, UnitPrice = 200m, LineTotal = 100m },
        },
    };

    private void SetupListRowWithoutItems(Guid saleId)
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(new PaginatedResponse<SaleResponse>
            {
                Items = new List<SaleResponse> { MakeListRowSale(saleId) },
                Page = 1,
                PageSize = 10,
                TotalCount = 1,
            }));
    }

    private void SetupDetailSale(Guid saleId)
    {
        _saleService
            .Setup(s => s.GetSaleAsync(saleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(MakeDetailSale(saleId)));
    }

    private static IElement DesktopListRow(IRenderedComponent<SalesHistory> cut) =>
        cut.Find("table tbody tr");

    [Fact]
    public void DetailModal_ListRowWithoutItems_RendersProductsQuantitiesAndLineTotalsFromDetail()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        SetupDetailSale(saleId);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        DesktopListRow(cut).Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid='sale-detail-item']").Count));

        // The clicked list row carried no items, so the modal must have fetched
        // the items-included sale from the detail endpoint.
        _saleService.Verify(s => s.GetSaleAsync(saleId, It.IsAny<CancellationToken>()), Times.Once);

        var quantities = cut.FindAll("[data-testid='sale-detail-item-quantity']")
            .Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(new[] { "2", "0.5" }, quantities);

        var totals = cut.FindAll("[data-testid='sale-detail-item-total']")
            .Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(new[] { "$30,00", "$100,00" }, totals);

        var products = cut.FindAll("[data-testid='sale-detail-item-product']")
            .Select(e => e.TextContent).ToList();
        Assert.Contains("Manzana", products[0]);
        Assert.Contains("$15,00 c/u", products[0]);
        Assert.Contains("Queso", products[1]);
        Assert.Contains("$200,00 c/u", products[1]);
    }

    [Fact]
    public void DetailModal_WhileDetailLoads_ShowsLoadingRowThenProducts()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        var gate = new TaskCompletionSource<QueryResult<SaleResponse>>();
        _saleService
            .Setup(s => s.GetSaleAsync(saleId, It.IsAny<CancellationToken>()))
            .Returns(gate.Task);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        DesktopListRow(cut).Click();

        // Detail request in flight: the product table announces loading instead
        // of rendering an empty table.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sale-detail-loading']")));
        Assert.Empty(cut.FindAll("[data-testid='sale-detail-item']"));

        gate.SetResult(QueryResultFixtures.Success(MakeDetailSale(saleId)));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid='sale-detail-item']").Count));
        Assert.Empty(cut.FindAll("[data-testid='sale-detail-loading']"));
    }

    [Fact]
    public void DetailModal_DetailFetchFails_ShowsVisibleErrorNotEmptyProductTable()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        _saleService
            .Setup(s => s.GetSaleAsync(saleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<SaleResponse>("boom"));

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        DesktopListRow(cut).Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sale-detail-error']")));

        // The modal stays open on the list row and never claims products.
        Assert.Contains("Detalle de venta", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='sale-detail-item']"));
        Assert.Contains("No se pudieron cargar los productos",
            cut.Find("[data-testid='sale-detail-error']").TextContent);
    }

    // bug-manager-keyboard-listeners-missing: the hand-rolled sale-detail
    // overlay must register its own Escape binding (priority 100, only while
    // open) — manager routes had no keyboard listener at all before.
    [Fact]
    public void SaleDetail_EscapeBinding_RegisteredAtPriority100_OnlyWhileOpen()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        SetupDetailSale(saleId);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        Assert.Equal("Escape", _escapeBinding!.Key);
        Assert.Equal(100, _escapePriority);
        Assert.False(_escapeCanExecute!());

        DesktopListRow(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains("Detalle de venta", cut.Markup));
        Assert.True(_escapeCanExecute!());
    }

    [Fact]
    public async Task SaleDetail_Escape_ClosesModal()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        SetupDetailSale(saleId);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        DesktopListRow(cut).Click();
        cut.WaitForAssertion(() => Assert.Contains("Detalle de venta", cut.Markup));

        await _escapeHandler!(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle de venta", cut.Markup));
        Assert.False(_escapeCanExecute!());
    }

    [Fact]
    public void Reprint_ListRowWithoutItems_HandsItemsIncludedSaleToReceiptAndThermalPrint()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        SetupDetailSale(saleId);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        cut.FindAll("[data-testid='sale-reprint-button']")[0].Click();

        // Thermal printing builds its product lines from Sale.Items, so the
        // Receipt must receive the items-included sale, not the list row.
        cut.WaitForAssertion(() =>
        {
            var receipt = cut.FindComponents<Receipt>().Single();
            Assert.Equal(2, receipt.Instance.Sale!.Items.Count);
        });

        cut.WaitForAssertion(() =>
            Assert.False(cut.Find("[data-testid='receipt-thermal-print']").IsDisabled()));
        cut.Find("[data-testid='receipt-thermal-print']").Click();

        _receiptPrintService.Verify(p => p.PrintThermalAsync(
            It.Is<SaleResponse>(s => s.Id == saleId && s.Items.Count == 2),
            It.IsAny<StoreDto>()), Times.Once);
    }

    [Fact]
    public void Reprint_DetailFetchFails_ShowsErrorAndDoesNotOpenReceipt()
    {
        var saleId = Guid.NewGuid();
        SetupListRowWithoutItems(saleId);
        _saleService
            .Setup(s => s.GetSaleAsync(saleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<SaleResponse>("boom"));

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        cut.FindAll("[data-testid='sale-reprint-button']")[0].Click();

        // A receipt that would print without products must not open; the failure
        // is surfaced on the page instead.
        cut.WaitForAssertion(() =>
            Assert.NotEmpty(cut.FindAll("[data-testid='sales-history-reprint-error']")));
        Assert.Empty(cut.FindComponents<Receipt>());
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

    // ---- List state model (bug-orders-and-sales-empty-copy-while-loading-and-on-failure)
    // Three states pinned per page: loading (spinner, never the empty copy),
    // failure on BOTH channels (thrown exception and QueryResult.IsError — error
    // copy + "Reintentar" re-running LoadData, Times-exactly), genuinely empty
    // (the empty copy only when the load succeeded with no data).

    [Fact]
    public void InitialLoad_InFlight_ShowsLoadingState_NotEmptyCopy()
    {
        var gate = new TaskCompletionSource();
        SetupDelayedSalesPage(1, gate, totalPages: 1);

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sales-history-loading']")));
        Assert.DoesNotContain("No hay ventas registradas en este periodo", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='sales-history-load-error']"));
        Assert.Empty(cut.FindAll("[data-testid='sales-history-load-failed']"));
    }

    [Fact]
    public void LoadThrows_ShowsErrorStateWithRetry_AndRetryRerunsLoadExactlyOnce()
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sales-history-load-error']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("No hay ventas registradas en este periodo", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='sales-history-loading']"));

        cut.Find("[data-testid='sales-history-retry']").Click();

        // Exactly the initial load + one explicit retry through LoadData.
        _saleService.Verify(
            s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void QueryResultFailure_ShowsFailedStateWithRetry_AndRetryRefetchesExactlyOnce()
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<PaginatedResponse<SaleResponse>>("boom"));

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sales-history-load-failed']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("No hay ventas registradas en este periodo", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='sales-history-loading']"));

        cut.Find("[data-testid='sales-history-retry']").Click();

        // Exactly the initial load + one explicit retry through LoadData.
        _saleService.Verify(
            s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void SuccessfulLoad_WithNoSales_ShowsEmptyCopy_Only()
    {
        _saleService
            .Setup(s => s.GetSalesAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(new PaginatedResponse<SaleResponse>
            {
                Items = new List<SaleResponse>(),
                Page = 1,
                PageSize = 10,
                TotalCount = 0,
            }));

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("No hay ventas registradas en este periodo", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='sales-history-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='sales-history-load-error']"));
        Assert.Empty(cut.FindAll("[data-testid='sales-history-load-failed']"));
    }

    // --- Sale-detail dialog semantics (composition of UI/ModalDialog) ---------
    // task-adopt-modal-dialog-in-remaining-overlays: the detail overlay composes
    // the ModalDialog primitive instead of hand-rolled markup. The full ARIA APG
    // contract (trap, focus move-in/restore, scroll lock) lives in
    // ModalDialogTest; these pin the composition on the page. The
    // KeyboardShortcutService Escape binding above stays — both paths land on
    // CloseSaleDetails, which is idempotent.

    private IRenderedComponent<SalesHistory> RenderWithOpenSaleDetail()
    {
        var cut = RenderWithSale();
        DesktopListRow(cut).Click();
        cut.WaitForAssertion(() => Assert.Contains("Detalle de venta", cut.Markup));
        return cut;
    }

    [Fact]
    public void SaleDetail_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = RenderWithOpenSaleDetail();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Detalle de venta", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public async Task SaleDetail_Escape_FromDocumentListener_Closes()
    {
        var cut = RenderWithOpenSaleDetail();

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }

    [Fact]
    public void SaleDetail_BackdropClick_Closes()
    {
        var cut = RenderWithOpenSaleDetail();

        cut.Find(".backdrop-blur-md").Click();

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }
}
