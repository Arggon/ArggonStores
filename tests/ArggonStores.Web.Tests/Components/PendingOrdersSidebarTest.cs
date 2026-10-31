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
    // banner in the sidebar while the list stays unchanged. The card footer is
    // gone (task-sidebar-cards-cleanup), so the flow is: card click → modal →
    // in-modal Entregar → confirmation; a failure keeps the modal open on the
    // confirmation section so the cashier can retry.
    [Fact]
    public async Task ExecuteAction_Failure_ShowsErrorBanner()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new System.Net.Http.HttpRequestException("network down"));
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");       // card click opens the modal
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        ClickDetailButton(cut, "Entregar");          // in-modal action
        cut.WaitForAssertion(() => Assert.Contains("¿Confirmar entrega", cut.Markup));
        ClickDetailButton(cut, "Confirmar entrega"); // executes the failing update

        cut.WaitForAssertion(() => Assert.Contains("No se pudo actualizar el pedido — reintentá", cut.Markup));
        Assert.Contains("Cliente Pagado", cut.Markup); // list unchanged
        Assert.Contains("Detalle del pedido", cut.Markup); // modal stays open
        Assert.Contains("¿Confirmar entrega", cut.Markup); // modal stays on the confirm section for a retry
        var banner = cut.Find("#pos-sidebar-action-error");
        Assert.Contains("alert", banner.GetAttribute("role"));
    }

    // task-pos-surface-silent-failures-to-cashier: a receipt fetch failure used
    // to be log-only — the cashier clicked "Recibo" and nothing happened.
    // Receipt lives only in the modal now (task-sidebar-cards-cleanup); the
    // in-modal print closes the detail modal first, so the banner shows in the
    // sidebar.
    [Fact]
    public async Task PrintReceipt_FetchFailure_ShowsErrorBanner()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        var saleService = new Mock<ISaleService>();
        saleService
            .Setup(s => s.GetSaleByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new System.Net.Http.HttpRequestException("network down"));
        Services.AddSingleton(saleService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        ClickDetailButton(cut, "Imprimir recibo");

        cut.WaitForAssertion(() => Assert.Contains("No se pudo cargar el recibo del pedido", cut.Markup));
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

        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        Assert.True(_escapeCanExecute!());
    }

    [Fact]
    public async Task OrderDetail_Escape_ClosesModal()
    {
        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        await _escapeHandler!(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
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

        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Detalle del pedido", cut.Find($"#{labelledBy}").TextContent.Trim());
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
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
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
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        cut.Find(".bg-on-surface\\/20").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
    }

    // bug-pos-pending-orders-detail-modal-light-background + the standard
    // centered-modal recipe (bug-modal-style-incongruences, DESIGN.md §9):
    // blurred /20 scrim, glass-modal panel with rounded-3xl/shadow-modal/
    // animate-modal-in — not a solid light card, not the old 80vh radius-less
    // panel, and the action row sits on the standard bg-primary palette.
    [Fact]
    public void OrderDetail_UsesStandardModalRecipe()
    {
        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Sidebar", cut.Markup));

        OpenDetail(cut);
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        var backdrop = cut.Find(".bg-on-surface\\/20");
        Assert.Contains("backdrop-blur-md", backdrop.ClassName);
        Assert.Contains("animate-fade-in", backdrop.ClassName);

        var dialog = cut.Find("[role='dialog']");
        Assert.Contains("glass-modal", dialog.ClassName);
        Assert.Contains("rounded-3xl", dialog.ClassName);
        Assert.Contains("shadow-modal", dialog.ClassName);
        Assert.Contains("animate-modal-in", dialog.ClassName);
        Assert.Contains("max-h-[90vh]", dialog.ClassName);
        Assert.DoesNotContain("bg-surface-container-lowest", dialog.ClassName);
    }

    // --- Cards are pure info cards (task-sidebar-cards-cleanup) ---------------
    // The per-card action footer (Pagar/Entregar/Recibo/Cancelar) is gone: the
    // clickable card header is the ONLY interaction and always opens the detail
    // modal in the PLAIN detail view (OpenDetail resets confirmingAction). Every
    // action lives in the modal.

    [Fact]
    public void Card_RendersNoActionFooter_OnlyHeaderOpensModal()
    {
        SetupPendingAndPaidOrders();

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        // No card-level action buttons at all while the modal is closed.
        var actionButtons = cut.FindAll("button")
            .Where(b => b.TextContent.Trim() is "Pagar" or "Entregar" or "Recibo")
            .ToList();
        Assert.Empty(actionButtons);
        Assert.DoesNotContain("Cancelar Pedido", cut.Markup); // the old close-icon quick action

        // The clickable header (order info + Ver detalle hint) is the only
        // interaction on the card.
        Assert.Equal(2, cut.FindAll("button.w-full").Count);
        Assert.Equal(2, cut.FindAll("button.w-full")
            .Count(b => b.TextContent.Contains("Ver detalle")));
    }

    [Fact]
    public void Card_Click_OpensModalInPlainDetail_NoConfirmationSection()
    {
        var (pending, _) = SetupPendingAndPaidOrders();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));

        OpenDetailFor(cut, "Cliente Pendiente");

        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        // Plain detail view: the confirmation section is NOT shown (OpenDetail
        // resets confirmingAction), the in-modal action row is.
        Assert.DoesNotContain("¿Confirmar", cut.Markup);
        Assert.Single(
            cut.Find("[role='dialog']").QuerySelectorAll("button"),
            b => b.TextContent.Trim() == "Pagar");
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never); // merely opening never touches the order
    }

    // --- In-modal confirmation flow (task-sidebar-confirm-in-modal) ------------
    // The in-modal Pagar/Entregar/Cancelar switch the open modal to the
    // confirmation section. ConfirmFromDetail captures id + status BEFORE
    // ExecuteAction (which nulls detailOrder/confirmingAction, closes the modal
    // and refreshes) — bug-pending-orders-detail-nre discipline. The receipt
    // button still closes first: its lambda must capture the id into a local
    // BEFORE CloseDetail. These pin the whole flow; no click path may throw.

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

    private static Mock<IOrderService> SetupUpdatingOrderService()
    {
        var orderService = new Mock<IOrderService>();
        orderService
            .Setup(s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return orderService;
    }

    // Volver returns to the detail view with the modal still open; from there
    // the in-modal Pagar re-enters the confirmation section.
    [Fact]
    public async Task Modal_Volver_ReturnsToDetail_AndPagarReshowsConfirm()
    {
        var (pending, _) = SetupPendingAndPaidOrders();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));

        OpenDetailFor(cut, "Cliente Pendiente");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, "Pagar");
        cut.WaitForAssertion(() => Assert.Contains("¿Confirmar pago", cut.Markup));

        ClickDetailButton(cut, "Volver");

        Assert.Contains("Detalle del pedido", cut.Markup); // modal stays open
        Assert.DoesNotContain("¿Confirmar pago", cut.Markup); // back to the detail view
        Assert.Single(
            cut.Find("[role='dialog']").QuerySelectorAll("button"),
            b => b.TextContent.Trim() == "Pagar"); // the action row is back
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never); // Volver never executes

        ClickDetailButton(cut, "Pagar");
        cut.WaitForAssertion(() => Assert.Contains("¿Confirmar pago", cut.Markup));

        ClickDetailButton(cut, "Confirmar pago");
        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(pending.Id, "Paid", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Backdrop/X/Escape all land on CloseDetail, which must also reset the
    // confirm state: reopen via the card header shows the plain detail view,
    // not the confirmation section, and the order stays untouched.
    [Fact]
    public async Task CloseDetail_BackdropClick_ResetsConfirmState()
    {
        var (pending, _) = SetupPendingAndPaidOrders();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));

        OpenDetailFor(cut, "Cliente Pendiente");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        ClickDetailButton(cut, "Pagar"); // in-modal action → confirmation section
        cut.WaitForAssertion(() => Assert.Contains("¿Confirmar pago", cut.Markup));

        cut.Find(".bg-on-surface\\/20").Click();
        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));

        OpenDetailFor(cut, "Cliente Pendiente"); // card header again
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));
        Assert.DoesNotContain("¿Confirmar pago", cut.Markup); // confirm state was reset
        Assert.Single(
            cut.Find("[role='dialog']").QuerySelectorAll("button"),
            b => b.TextContent.Trim() == "Pagar");
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DetailModal_Pagar_ShowsConfirmSection_ConfirmsPaid()
    {
        var (pending, _) = SetupPendingAndPaidOrders();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));

        OpenDetailFor(cut, "Cliente Pendiente");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, "Pagar");

        // The modal does NOT close on the action click: it switches to the
        // confirmation section in place.
        Assert.Contains("Detalle del pedido", cut.Markup);
        Assert.Contains("¿Confirmar pago de $100,00 — Cliente Pendiente?", cut.Markup);

        ClickDetailButton(cut, "Confirmar pago");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(pending.Id, "Paid", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DetailModal_Entregar_ShowsConfirmSection_ConfirmsFulfilled()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, "Entregar");

        Assert.Contains("Detalle del pedido", cut.Markup);
        Assert.Contains("¿Confirmar entrega de $150,00 — Cliente Pagado?", cut.Markup);

        ClickDetailButton(cut, "Confirmar entrega");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(paid.Id, "Fulfilled", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DetailModal_Cancelar_ShowsConfirmSection_ConfirmsCancelled()
    {
        var (_, paid) = SetupPendingAndPaidOrders();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pagado", cut.Markup));

        OpenDetailFor(cut, "Cliente Pagado");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, "Cancelar");

        Assert.Contains("Detalle del pedido", cut.Markup);
        Assert.Contains("¿Confirmar cancelación de $150,00 — Cliente Pagado?", cut.Markup);

        ClickDetailButton(cut, "Confirmar cancelación");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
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
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, "Imprimir recibo");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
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
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, "Imprimir recibo");

        cut.WaitForAssertion(() => Assert.Contains("No se encontró el recibo del pedido", cut.Markup));
        Assert.DoesNotContain("Detalle del pedido", cut.Markup);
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

    // ── Cash pickup orders (task-pickup-cash-payment) ─────────────────────────

    private EcommerceOrderDto SetupPendingCashOrder()
    {
        var cash = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = "Cliente Efectivo",
            PaymentStatus = "Pending",
            PaymentMethod = "Cash",
            Total = 100m,
            CreatedAt = OrderCreatedAtUtc,
        };
        _poller.Setup(p => p.GetPending()).Returns(new List<EcommerceOrderDto> { cash });
        return cash;
    }

    [Fact]
    public void CashOrder_Card_ShowsEfectivoBadge()
    {
        SetupPendingCashOrder();

        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Efectivo", cut.Markup));
        Assert.Single(cut.FindAll("[data-testid='order-cash-badge']"));
        Assert.Contains("Efectivo", cut.Markup);
    }

    [Fact]
    public void CardOrder_ShowsNoEfectivoBadge()
    {
        SetupPendingAndPaidOrders();

        var cut = Render<PendingOrdersSidebar>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='order-cash-badge']"));
    }

    [Fact]
    public async Task CashOrder_Modal_ShowsEfectivoBadge_AndConfirmIsCobrarEfectivo()
    {
        var cash = SetupPendingCashOrder();
        var orderService = SetupUpdatingOrderService();
        Services.AddSingleton(orderService.Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Efectivo", cut.Markup));

        OpenDetailFor(cut, "Cliente Efectivo");
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        // The Estado row in the modal carries the chip (the card behind keeps
        // its own — the list is still rendered under the overlay).
        Assert.Equal(2, cut.FindAll("[data-testid='order-cash-badge']").Count);
        Assert.Single(cut.Find("[role='dialog']").QuerySelectorAll("[data-testid='order-cash-badge']"));

        ClickDetailButton(cut, "Pagar");
        cut.WaitForAssertion(() => Assert.Contains("¿Confirmar pago de $100,00 — Cliente Efectivo?", cut.Markup));

        // Cash collection wording; the prompt itself stays the pago prompt.
        Assert.Contains("Cobrar efectivo", cut.Markup);
        ClickDetailButton(cut, "Cobrar efectivo");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Detalle del pedido", cut.Markup));
        orderService.Verify(
            s => s.UpdateOrderStatusAsync(cash.Id, "Paid", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    // bug #689 / QA L5: on narrow screens the detail modal's labels must not run
    // into their values — rows keep a gap, labels never shrink, values may wrap
    // (long emails break anywhere instead of being cut off).
    [Fact]
    public void OrderDetail_LabelValueRows_KeepGap_AndValuesWrap()
    {
        var cut = Render<PendingOrdersSidebar>();
        OpenDetail(cut);

        var rows = cut.FindAll("[role='dialog'] .space-y-3 > div.flex");
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            // UX P3-2: stacked (label above value) below sm, side by side with a gap from sm.
            Assert.Contains("flex-col", row.ClassList);
            Assert.Contains("sm:flex-row", row.ClassList);
            Assert.Contains("sm:gap-4", row.ClassList);
            Assert.Contains("shrink-0", row.Children[0].ClassList);
        }

        var email = cut.Find("[data-testid='order-detail-email']");
        Assert.Contains("break-all", email.ClassList);
        Assert.Contains("min-w-0", email.ClassList);
        Assert.Contains("break-words", cut.Find("[data-testid='order-detail-customer']").ClassList);
    }

    // Rendered standalone (no PosLayout outlet cascade) the overlays stay inline.
    [Fact]
    public void OrderDetail_Standalone_RendersInline()
    {
        var cut = Render<PendingOrdersSidebar>();
        OpenDetail(cut);

        Assert.Single(cut.FindAll("[role='dialog']"));
    }

    // bug #689 (QA on #701): under PosLayout the overlay is projected into the
    // layout-root SectionOutlet. Escape from inside the dialog (ModalDialog's
    // own keydown → OnClose) used to re-render the stale dialog content after
    // CloseDetail nulled detailOrder → NullReferenceException and a dead POS.
    [Fact]
    public void OrderDetail_Escape_InsideDialog_UnderOverlayOutlet_ClosesWithoutError()
    {
        var host = Render(builder =>
        {
            builder.OpenComponent<CascadingValue<bool>>(0);
            builder.AddAttribute(1, "Name", "PosOverlayOutlet");
            builder.AddAttribute(2, "Value", true);
            builder.AddAttribute(3, "IsFixed", true);
            builder.AddAttribute(4, "ChildContent", (Microsoft.AspNetCore.Components.RenderFragment)(b =>
            {
                b.OpenComponent<PendingOrdersSidebar>(0);
                b.CloseComponent();
            }));
            builder.CloseComponent();
            builder.OpenComponent<Microsoft.AspNetCore.Components.Sections.SectionOutlet>(5);
            builder.AddAttribute(6, "SectionName", ArggonStores.Web.Layouts.PosOverlaySection.Name);
            builder.CloseComponent();
        });

        host.Find("button.w-full").Click();
        Assert.Single(host.FindAll("[role='dialog']"));

        var ex = Record.Exception(() =>
            host.Find("[role='dialog']").KeyDown(new KeyboardEventArgs { Key = "Escape" }));

        Assert.Null(ex);
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("[role='dialog']")));
        // The sidebar is still alive: the order can be reopened and closed again.
        host.Find("button.w-full").Click();
        Assert.Single(host.FindAll("[role='dialog']"));
        host.Find("[role='dialog'] button[aria-label='Cerrar']").Click();
        Assert.Empty(host.FindAll("[role='dialog']"));
    }

    // bug #689 / UX P1-2: the Escape that ModalDialog handled must stay claimed by
    // the sidebar's registry binding (priority 100) so the POS drawer binding
    // (priority 10) doesn't also close the mobile drawer on the same keystroke.
    [Fact]
    public async Task OrderDetail_EscapeFromDialog_ClaimsThatKeystrokeOnce_SoDrawerStaysOpen()
    {
        var cut = Render<PendingOrdersSidebar>();
        OpenDetail(cut);

        cut.Find("[role='dialog']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.DoesNotContain("Detalle del pedido", cut.Markup);
        Assert.True(_escapeCanExecute!());

        // The registry dispatch of that same keystroke consumes the one-shot
        // claim; the binding then releases Escape, so the next one reaches the
        // drawer (no timing window).
        await cut.InvokeAsync(() => _escapeHandler!(new KeyboardEventArgs { Key = "Escape" }));
        Assert.False(_escapeCanExecute!());
        Assert.DoesNotContain("Detalle del pedido", cut.Markup);
    }

    // UX P2-1 / P3-1: 44px touch targets and a named close button.
    [Fact]
    public void OrderDetail_CloseAndActions_Have44pxTargets_AndCloseIsNamed()
    {
        var cut = Render<PendingOrdersSidebar>();
        OpenDetail(cut);

        var close = cut.Find("[role='dialog'] button[aria-label='Cerrar']");
        Assert.Contains("min-h-[44px]", close.ClassList);
        Assert.Contains("min-w-[44px]", close.ClassList);
        Assert.Equal("true", close.QuerySelector("span")!.GetAttribute("aria-hidden"));
        foreach (var b in cut.FindAll("[role='dialog'] .mt-6 button"))
        {
            Assert.Contains("min-h-[44px]", b.ClassList);
        }
    }

    // Follow-up to #1091 P2: ConfirmButtonClass (primary + destructive) must keep the
    // same 44px floor as the sibling Volver / action-row buttons.
    [Theory]
    [InlineData("Pagar", "Confirmar pago")]
    [InlineData("Cancelar", "Confirmar cancelación")]
    public void ConfirmButtonClass_IncludesMinHeight44px(string actionLabel, string confirmLabel)
    {
        SetupPendingAndPaidOrders();
        Services.AddSingleton(SetupUpdatingOrderService().Object);

        var cut = Render<PendingOrdersSidebar>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Pendiente", cut.Markup));

        // Cancelar exists on the paid-order detail; Pagar on the pending one.
        var customer = actionLabel == "Cancelar" ? "Cliente Pagado" : "Cliente Pendiente";
        OpenDetailFor(cut, customer);
        cut.WaitForAssertion(() => Assert.Contains("Detalle del pedido", cut.Markup));

        ClickDetailButton(cut, actionLabel);
        cut.WaitForAssertion(() => Assert.Contains(confirmLabel, cut.Markup));

        var confirm = cut.Find("[role='dialog']")
            .QuerySelectorAll("button")
            .Single(b => b.TextContent.Trim() == confirmLabel);
        Assert.Contains("min-h-[44px]", confirm.ClassList);
    }

    // The order card header is the full-width button that opens the detail
    // overlay.
    private static void OpenDetail(IRenderedComponent<PendingOrdersSidebar> cut)
        => cut.Find("button.w-full").Click();

    // Opens the detail overlay for one specific order — the header button carries
    // the customer name, which disambiguates when several orders are listed.
    private static void OpenDetailFor(IRenderedComponent<PendingOrdersSidebar> cut, string customerName)
        => cut.FindAll("button.w-full")
            .Single(b => b.TextContent.Contains(customerName))
            .Click();

    // Detail-modal action buttons live inside the dialog; the card headers are
    // the only other buttons and carry no action labels, so the match can stay
    // scoped to the dialog.
    private static void ClickDetailButton(IRenderedComponent<PendingOrdersSidebar> cut, string text)
    {
        var button = cut.Find("[role='dialog']")
            .QuerySelectorAll("button")
            .Single(b => b.TextContent.Trim() == text);
        button.Click();
    }
}
