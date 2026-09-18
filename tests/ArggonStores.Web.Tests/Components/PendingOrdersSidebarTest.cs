using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class PendingOrdersSidebarTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedBuenosAires = "00:00";
    private static readonly DateTimeOffset OrderCreatedAtUtc =
        new(2026, 8, 1, 3, 0, 0, TimeSpan.Zero);

    private readonly Mock<IPendingOrdersPoller> _poller = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public PendingOrdersSidebarTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        Services.AddSingleton(new Mock<IOrderService>().Object);
        Services.AddSingleton(new Mock<ISaleService>().Object);
        Services.AddSingleton(_poller.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.TimeOnly, CultureInfo.InvariantCulture));

        _poller.Setup(p => p.RefreshAsync()).ReturnsAsync(true);
        _poller.Setup(p => p.GetPending()).Returns(new List<EcommerceOrderDto>
        {
            new()
            {
                CustomerName = "Cliente Sidebar",
                PaymentStatus = "Paid",
                Total = 150m,
                CreatedAt = OrderCreatedAtUtc,
            },
        });
    }

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void OrderRow_RendersConvertedFormattedTime_NotRawUtc()
    {
        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains(FormattedBuenosAires, cut.Markup));

        Assert.DoesNotContain("03:00", cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void FormatTime_UsesTimeOnlyPattern_WithResolvedZone()
    {
        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(OrderCreatedAtUtc, DateTimeFormats.TimeOnly, BuenosAires),
            Times.Once);
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "00:00")]
    [InlineData("UTC", "03:00")]
    public void Renders_TimeInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }

    [Fact]
    public void SecondaryText_UsesAaMutedToken_NotLowOpacityWhite()
    {
        // WCAG 2.1 AA regression (bug-issue-52): text-white/40 fails 4.5:1 on
        // chrome-dark/chrome-dark-hover; informational metadata must use text-on-dark-muted.
        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        Assert.NotEmpty(cut.FindAll(".text-on-dark-muted"));
        Assert.DoesNotContain("text-white/30", cut.Markup);
        Assert.DoesNotContain("text-white/40", cut.Markup);
    }

    // task-pos-surface-silent-failures-to-cashier: a failed status update used
    // to be log-only — the cashier saw nothing. It must render a visible error
    // banner in the sidebar while the list stays unchanged.
    [Fact]
    public async Task ExecuteAction_Failure_ShowsErrorBanner()
    {
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new System.Net.Http.HttpRequestException("network down"));
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        ClickButton(cut, "Entregar");           // opens the confirm prompt
        ClickButton(cut, "Sí");                 // executes the failing update

        cut.WaitForAssertion(() => Assert.Contains("No se pudo actualizar el pedido — reintente", cut.Markup));
        Assert.Contains("Cliente Sidebar", cut.Markup); // list unchanged
        var banner = cut.Find("#pos-sidebar-action-error");
        Assert.Contains("alert", banner.GetAttribute("role"));
    }

    // task-pos-surface-silent-failures-to-cashier: a receipt fetch failure used
    // to be log-only — the cashier clicked "Recibo" and nothing happened.
    [Fact]
    public async Task PrintReceipt_FetchFailure_ShowsErrorBanner()
    {
        var saleService = new Mock<ISaleService>();
        saleService
            .Setup(s => s.GetSaleByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new System.Net.Http.HttpRequestException("network down"));
        Services.AddSingleton(saleService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        ClickButton(cut, "Recibo");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo cargar el recibo del pedido", cut.Markup));
    }

    // task-pos-surface-silent-failures-to-cashier: a paid order without a
    // matching sale used to be a silent no-op on "Recibo".
    [Fact]
    public async Task PrintReceipt_MissingSale_ShowsErrorBanner()
    {
        var saleService = new Mock<ISaleService>();
        saleService
            .Setup(s => s.GetSaleByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<SaleResponse>(null, false, false, null, false));
        Services.AddSingleton(saleService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        ClickButton(cut, "Recibo");

        cut.WaitForAssertion(() => Assert.Contains("No se encontró el recibo del pedido", cut.Markup));
    }

    // Happy path unchanged: receipt modal still opens on success.
    [Fact]
    public async Task PrintReceipt_Success_OpensReceiptModal_NoBanner()
    {
        // Receipt.razor self-injects these (repo pattern); loose mocks suffice.
        Services.AddSingleton(new Mock<IReceiptPrintService>().Object);
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);
        var shortcuts = new Mock<IKeyboardShortcutService>();
        shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(shortcuts.Object);

        var saleService = new Mock<ISaleService>();
        saleService
            .Setup(s => s.GetSaleByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<SaleResponse>(new SaleResponse(), false, false, null, false));
        Services.AddSingleton(saleService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        ClickButton(cut, "Recibo");

        cut.WaitForAssertion(() => Assert.Contains("Recibo", cut.Markup));
        Assert.DoesNotContain("No se pudo cargar el recibo", cut.Markup);
        Assert.DoesNotContain("No se encontró el recibo", cut.Markup);
    }

    // task-issue-60: the old binary ternary labeled Authorized/Failed/Refunded/
    // Cancelled all as "Pagado" (lossy); every status must render through
    // OrderStatusDisplay.GetPaymentStatusLabel.
    [Theory]
    [InlineData("Pending", "Pendiente")]
    [InlineData("Authorized", "Autorizado")]
    [InlineData("Paid", "Pagado")]
    [InlineData("Failed", "Fallido")]
    [InlineData("Refunded", "Reembolsado")]
    [InlineData("Cancelled", "Anulado")]
    public void OrderRow_RendersCanonicalStatusLabel_ForEveryPaymentStatus(string status, string expectedLabel)
    {
        _poller.Setup(p => p.GetPending()).Returns(new List<EcommerceOrderDto>
        {
            new()
            {
                CustomerName = "Cliente Sidebar",
                PaymentStatus = status,
                Total = 150m,
                CreatedAt = OrderCreatedAtUtc,
            },
        });

        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains(expectedLabel, cut.Markup));
    }

    private static void ClickButton(IRenderedComponent<PendingOrdersSidebar> cut, string text)
    {
        var button = cut.FindAll("button")
            .Single(b => b.TextContent.Trim() == text);
        button.Click();
    }
}
