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

        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(TimeProvider.System);

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        Services.AddSingleton(_receiptPrintService.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);
        _storeAccess.SetupGet(a => a.CanCreatePosSale).Returns(true);
        Services.AddSingleton(_storeAccess.Object);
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

    [Fact]
    public void SearchInput_HasAccessibleNameBeyondPlaceholder()
    {
        var cut = Render<SalesHistory>();

        var search = cut.Find("input[placeholder='Buscar por recibo o cajero...']");
        Assert.Equal("Buscar por recibo o cajero", search.GetAttribute("aria-label"));
    }

    [Fact]
    public void PosDenied_HidesVoidActions_KeepsReprint()
    {
        _storeAccess.SetupGet(a => a.CanCreatePosSale).Returns(false);

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));
        Assert.DoesNotContain("Anular", cut.Markup);
        Assert.NotEmpty(cut.FindAll("[data-testid='sale-reprint-button']"));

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
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        Assert.Equal("sales-history-from", cut.Find("#sales-history-from").GetAttribute("id"));
        Assert.Equal("sales-history-to", cut.Find("#sales-history-to").GetAttribute("id"));
        Assert.Equal("Desde:", cut.Find("label[for='sales-history-from']").TextContent);
        Assert.Equal("Hasta:", cut.Find("label[for='sales-history-to']").TextContent);
    }


    [Fact]
    public void DateRange_Defaults_Desde30DaysAgoHastaToday_AndInitialLoadSendsExactBounds()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd"),
            cut.Find("#sales-history-to").GetAttribute("value"));
        Assert.Equal(DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"),
            cut.Find("#sales-history-from").GetAttribute("value"));

        _saleService.Verify(s => s.GetSalesAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                DateTime.Today.AddDays(-30), DateTime.Today,
                It.IsAny<CancellationToken>()),
            Times.Once());
    }

    [Fact]
    public void DateRange_PickedHasta_SendsPickedMidnightExactly_NeverPreAddedDay()
    {
        var cut = RenderWithSale();
        _saleService.Invocations.Clear();

        cut.Find("#sales-history-to").Change("2026-08-15");

        cut.WaitForAssertion(() => _saleService.Verify(s => s.GetSalesAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), new DateTime(2026, 8, 15, 0, 0, 0),
                It.IsAny<CancellationToken>()),
            Times.Once()));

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

        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));
        Assert.Contains(expectedLabel, cut.Markup);
    }

    [Fact]
    public async Task DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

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

        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        cut.Render();
        Assert.Equal(0, CountSalesCalls("rec"));

        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        await seam.AwaitSeam();

        Assert.Equal(1, CountSalesCalls("rec"));
    }

    [Fact]
    public async Task DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);

        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("input[placeholder='Buscar por recibo o cajero...']").Input("rec"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: cut.Instance.SearchDebounceTaskForTests);
        await cut.Instance.DisposeAsync();
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));

        var debounceTask = await seam.AwaitSeam();

        Assert.True(debounceTask.IsCompleted);
        Assert.Equal(0, CountSalesCalls("rec"));
    }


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
        var cut = Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("div.grid.xl\\:grid-cols-3")));

        var statGrid = cut.Find("div.grid.xl\\:grid-cols-3");
        Assert.Equal(3, statGrid.Children.Count);
        foreach (var card in statGrid.Children)
        {
            AssertNoHoverPop(card);
        }
    }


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

        Assert.Contains("hidden lg:block", cut.Markup);
        Assert.Contains("<table", cut.Markup);

        var cards = MobileCardList(cut).QuerySelectorAll(".cursor-pointer");
        Assert.NotEmpty(cards);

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
        Assert.Contains("Completada", card.TextContent);
        Assert.Contains("Efectivo", card.TextContent);
        Assert.Contains("150", card.TextContent);
        Assert.Contains(FormattedBuenosAires, card.TextContent);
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

        Assert.Contains("Anulada", card.TextContent);
        Assert.Empty(card.QuerySelectorAll("button"));
        Assert.Contains("opacity-60", card.ClassName);
        var total = card.QuerySelector(".font-bold")!;
        Assert.Contains("line-through", total.ClassName);
    }


    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void DesktopRow_Focusable_AndEnterSpaceActivation_OpensSaleDetailModal(string key)
    {
        var cut = RenderWithSale();

        Assert.Equal("0", DesktopListRow(cut).GetAttribute("tabindex"));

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

        cut.InvokeAsync(() => MobileCardList(cut).QuerySelector(".cursor-pointer")!
            .QuerySelector(".items-center.gap-2")!.KeyDown("Enter"));

        Assert.DoesNotContain("Detalle de venta", cut.Markup);
    }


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

        Assert.Contains("Detalle de venta", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='sale-detail-item']"));
        Assert.Contains("No se pudieron cargar los productos",
            cut.Find("[data-testid='sale-detail-error']").TextContent);
    }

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

        cut.WaitForAssertion(() =>
            Assert.NotEmpty(cut.FindAll("[data-testid='sales-history-reprint-error']")));
        Assert.Empty(cut.FindComponents<Receipt>());
    }

    private int CountSalesCalls(string searchTerm) =>
        _saleService.Invocations.Count(i =>
            i.Method.Name == nameof(ISaleService.GetSalesAsync)
            && Equals(i.Arguments[2], searchTerm));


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
        Assert.True(buttons[0].IsDisabled());
        Assert.False(buttons[^1].IsDisabled());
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
