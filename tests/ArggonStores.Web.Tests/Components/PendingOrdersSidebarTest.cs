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
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();
    private readonly Guid _storeId = Guid.NewGuid();

    private KeyBinding? _escapeBinding;
    private int _escapePriority;
    private Func<bool>? _escapeCanExecute;
    private Func<KeyboardEventArgs, Task>? _escapeHandler;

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
        // The nested OrdersHubStatusChip (task-signalr-initial-connect-retry) resolves
        // the hub client; a loose mock renders the Disconnected chip, which none of
        // these assertions inspect.
        Services.AddSingleton(new Mock<IOrdersHubClient>().Object);

        // The sidebar and the nested Receipt resolve the keyboard service.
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

    // bug-manager-keyboard-listeners-missing: the hand-rolled order-detail
    // overlay registered no Escape binding at all, so Escape was dead even on
    // POS routes where the listener runs.
    [Fact]
    public void OrderDetail_EscapeBinding_RegisteredAtPriority100_OnlyWhileOpen()
    {
        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        Assert.Equal("Escape", _escapeBinding!.Key);
        Assert.Equal(100, _escapePriority);
        Assert.False(_escapeCanExecute!());

        OpenDetail(cut);

        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));
        Assert.True(_escapeCanExecute!());
    }

    [Fact]
    public async Task OrderDetail_Escape_ClosesModal()
    {
        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        await _escapeHandler!(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
        Assert.False(_escapeCanExecute!());
    }

    // --- Order-detail dialog semantics (composition of UI/ModalDialog) --------
    // task-adopt-modal-dialog-in-remaining-overlays: the detail overlay composes
    // the ModalDialog primitive instead of hand-rolled markup. The full ARIA APG
    // contract (trap, focus move-in/restore, scroll lock) lives in
    // ModalDialogTest; these pin the composition: the dialog renders with an
    // accessible name, the protocol activates/releases with the overlay, and the
    // document-level Escape closes without touching any order action. The
    // registry Escape binding pinned above stays — both paths land on
    // CloseDetail, which is idempotent.

    [Fact]
    public void OrderDetail_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);

        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));
        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Detalle del Pedido", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public async Task OrderDetail_ActivatesProtocol_ReleasingOnClose()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);
        cut.WaitForAssertion(() => module.VerifyInvoke("activateDialog", 1));
        JSInterop.VerifyNotInvoke("deactivateDialog");

        await _escapeHandler!(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => module.VerifyInvoke("deactivateDialog", 1));
    }

    // The ModalDialog primitive also closes on document-level Escape (its own
    // JSInvokable OnEscape, invoked from js/modalDialog.js when focus rests
    // outside the panel) — closing must never confirm a status action.
    [Fact]
    public async Task OrderDetail_Escape_FromDocumentListener_Closes()
    {
        var orderService = new Mock<IOrderService>();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void OrderDetail_BackdropClick_Closes()
    {
        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        cut.Find(".bg-on-dark\\/40").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
    }

    // bug-pending-orders-detail-nre: the four detail-modal action buttons ran
    // CloseDetail() first — which nulls detailOrder — and then read
    // detailOrder.Id, throwing a NullReferenceException on every click
    // (Pagar/Entregar/Imprimir Recibo/Cancelar). The lambdas must capture the
    // id into a local BEFORE closing. These pin the fix: each button closes
    // the modal without throwing and still opens its follow-up (confirm
    // prompt or receipt) with the right order id.

    private (EcommerceOrderDto Pending, EcommerceOrderDto Paid) SetupPendingAndPaidOrders()
    {
        var pending = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = "Cliente Pendiente",
            PaymentStatus = "Pending",
            Total = 100m,
            CreatedAt = OrderCreatedAtUtc,
        };
        var paid = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = "Cliente Pagado",
            PaymentStatus = "Paid",
            Total = 150m,
            CreatedAt = OrderCreatedAtUtc,
        };
        _poller.Setup(p => p.GetPending()).Returns(new List<EcommerceOrderDto> { pending, paid });
        return (pending, paid);
    }

    [Fact]
    public async Task DetailModal_Pagar_CapturesIdBeforeClose_OpensConfirm()
    {
        var (pending, _) = SetupPendingAndPaidOrders();
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));

        OpenDetailFor(cut, "Cliente Pendiente");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        ClickDetailButton(cut, "Pagar");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
        Assert.Contains("¿Confirmar?", cut.Markup);

        ClickButton(cut, "Sí");
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(pending.Id, "Paid", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DetailModal_Entregar_CapturesIdBeforeClose_OpensConfirm()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        ClickDetailButton(cut, "Entregar");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
        Assert.Contains("¿Confirmar?", cut.Markup);

        ClickButton(cut, "Sí");
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(paid.Id, "Fulfilled", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DetailModal_Cancelar_CapturesIdBeforeClose_OpensConfirm()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        ClickDetailButton(cut, "Cancelar");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
        Assert.Contains("¿Confirmar?", cut.Markup);

        ClickButton(cut, "Sí");
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(paid.Id, "Cancelled", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DetailModal_ImprimirRecibo_CapturesIdBeforeClose_OpensReceiptModal()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        // Receipt.razor self-injects these (repo pattern); loose mocks suffice.
        Services.AddSingleton(new Mock<IReceiptPrintService>().Object);
        Services.AddSingleton(new Mock<IStoreCrudService>().Object);
        Services.AddSingleton(new Mock<IApiClient>().Object);

        var saleService = new Mock<ISaleService>();
        saleService
            .Setup(s => s.GetSaleByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<SaleResponse>(new SaleResponse(), false, false, null, false));
        Services.AddSingleton(saleService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));
        Assert.Empty(cut.FindComponents<Receipt>());

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        ClickDetailButton(cut, "Imprimir Recibo");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del Pedido", cut.Markup));
        Assert.Single(cut.FindComponents<Receipt>());
        saleService.Verify(
            s => s.GetSaleByExternalIdAsync(paid.Id.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // The paid order without a matching sale keeps surfacing the visible error
    // banner from the detail-modal path too (no silent no-op).
    [Fact]
    public async Task DetailModal_ImprimirRecibo_MissingSale_ShowsErrorBanner()
    {
        SetupPendingAndPaidOrders();
        var saleService = new Mock<ISaleService>();
        saleService
            .Setup(s => s.GetSaleByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<SaleResponse>(null, false, false, null, false));
        Services.AddSingleton(saleService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del Pedido", cut.Markup));

        ClickDetailButton(cut, "Imprimir Recibo");

        cut.WaitForAssertion(() => Assert.Contains("No se encontró el recibo del pedido", cut.Markup));
        Assert.DoesNotContain("Detalle del Pedido", cut.Markup);
        Assert.Empty(cut.FindComponents<Receipt>());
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

    // The order row is the full-width button that opens the detail overlay.
    private static void OpenDetail(IRenderedComponent<PendingOrdersSidebar> cut)
        => cut.Find("button.w-full").Click();

    // Opens the detail overlay for one specific order — the row button carries
    // the customer name, which disambiguates when several orders are listed.
    private static void OpenDetailFor(IRenderedComponent<PendingOrdersSidebar> cut, string customerName)
        => cut.FindAll("button.w-full")
            .Single(b => b.TextContent.Contains(customerName))
            .Click();

    // Detail-modal action buttons live inside the dialog; the list rows below
    // render identically-labelled buttons (Pagar/Entregar/Recibo), so the
    // match must be scoped to the dialog.
    private static void ClickDetailButton(IRenderedComponent<PendingOrdersSidebar> cut, string text)
    {
        var button = cut.Find("[role='dialog']")
            .QuerySelectorAll("button")
            .Single(b => b.TextContent.Trim() == text);
        button.Click();
    }
}
