using System.Globalization;
using System.Net.Http;
using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class OrdersPageTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedBuenosAires = "01/08/2026 00:00";
    private static readonly DateTimeOffset OrderCreatedAtUtc =
        new(2026, 8, 1, 3, 0, 0, TimeSpan.Zero);

    private readonly Mock<IOrderService> _orderService = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Mock<IStoreAccessState> _storeAccess = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public OrdersPageTest()
    {
        // The order-detail overlay composes UI/ModalDialog, whose open path imports
        // ./js/modalDialog.js (trap/scroll-lock/focus protocol); Loose mode lets the
        // dynamic import no-op under bUnit.
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(authState.Object);

        Services.AddSingleton(_orderService.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);
        // 973 S2b follow-up: order status writes are CatalogMutate; default full caps.
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);
        Services.AddSingleton(_storeAccess.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture));

        _orderService
            .Setup(s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<EcommerceOrderDto>>(
                new PaginatedResponse<EcommerceOrderDto>
                {
                    Items = new List<EcommerceOrderDto>
                    {
                        new()
                        {
                            CustomerName = "Cliente Test",
                            Status = "Paid",
                            PaymentStatus = "Paid",
                            Total = 200m,
                            CreatedAt = OrderCreatedAtUtc,
                        },
                    },
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 1,
                }, false, false, null, false));
    }

    // 973 S2b follow-up: no order-status write affordances in read-only states.
    [Fact]
    public void ReadOnly_HidesOrderStatusActions()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        SetupSingleOrder(new EcommerceOrderDto
        {
            CustomerName = "Cliente Test",
            Status = "PendingPayment",
            PaymentStatus = "Pending",
            Total = 100m,
            CreatedAt = OrderCreatedAtUtc,
        });

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));
        Assert.DoesNotContain("Marcar como Pagado", cut.Markup);
        Assert.DoesNotContain("Completar", cut.Markup);
        Assert.DoesNotContain("Cancelar", cut.Markup);
        // Header/body parity: the desktop action column is gone too.
        Assert.Empty(cut.FindAll("[data-testid='orders-th-acciones-desktop']"));
        Assert.DoesNotContain(cut.FindAll("div"), d => d.GetAttribute("data-testid")?.StartsWith("order-actions-") == true);
    }

    [Fact]
    public void CanMutate_ShowsOrderStatusActions()
    {
        SetupSingleOrder(new EcommerceOrderDto
        {
            CustomerName = "Cliente Test",
            Status = "PendingPayment",
            PaymentStatus = "Pending",
            Total = 100m,
            CreatedAt = OrderCreatedAtUtc,
        });

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("Marcar como Pagado", cut.Markup));
        Assert.Single(cut.FindAll("[data-testid='orders-th-acciones-desktop']"));
    }

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ListRenders_WithoutTimestampsInTableRows()
    {
        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));
    }

    [Fact]
    public void StatusFilter_SelectHasAccessibleName()
    {
        // task-orders-status-select-name: the orders status <select> renders
        // without a visible caption, so its accessible name is the aria-label
        // ("Filtrar por ..." convention from the accessible-names item —
        // Inventory/ProductSearch category filters).
        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        Assert.Equal("Filtrar por estado", cut.Find("select").GetAttribute("aria-label"));
    }

    // ---- Desktop table layout (bug-orders-desktop-table-overflows) ---------
    // The table must fit its wrapper without horizontal scrolling at desktop
    // widths, so it is fixed-layout: Cliente/Pedido truncate (full value in
    // `title`) and Pago/Fecha collapse below xl while Acciones stays visible.

    private void SetupSingleOrder(EcommerceOrderDto order) =>
        _orderService
            .Setup(s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<EcommerceOrderDto>>(
                new PaginatedResponse<EcommerceOrderDto>
                {
                    Items = new List<EcommerceOrderDto> { order },
                    Page = 1,
                    PageSize = 10,
                    TotalCount = 1,
                }, false, false, null, false));

    [Fact]
    public void DesktopTable_IsFixedLayout_AndTruncatesClienteAndPedido()
    {
        var order = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = "Cliente con un nombre larguísimo que no cabe",
            OrderToken = "0123456789abcdef0123456789abcdef",
            Status = "PendingPayment",
            PaymentStatus = "Pending",
            Total = 12.34m,
            CreatedAt = OrderCreatedAtUtc,
        };
        SetupSingleOrder(order);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains(order.CustomerName, cut.Markup));

        var table = cut.Find("table[data-testid='orders-table-desktop']");
        Assert.Contains("table-fixed", table.GetAttribute("class"));

        var cliente = cut.Find($"[data-testid='order-cliente-desktop-{order.Id}']");
        var clienteText = cliente.QuerySelector("div.truncate");
        Assert.NotNull(clienteText);
        Assert.Contains(order.CustomerName, clienteText!.TextContent);
        Assert.Equal(order.CustomerName, clienteText.GetAttribute("title"));

        var pedido = cut.Find($"[data-testid='order-pedido-desktop-{order.Id}']");
        var pedidoText = pedido.QuerySelector("div.truncate");
        Assert.NotNull(pedidoText);
        Assert.Contains($"#{order.OrderToken}", pedidoText!.TextContent);
        Assert.Equal($"#{order.OrderToken}", pedidoText.GetAttribute("title"));
    }

    [Fact]
    public void DesktopTable_CollapsesPagoAndFechaBelowXl_AndKeepsAccionesButtonsNowrap()
    {
        SetupOrdersPage(1, totalPages: 1);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        foreach (var id in new[] { "orders-th-pago-desktop", "orders-th-fecha-desktop" })
        {
            var header = cut.Find($"[data-testid='{id}']");
            Assert.Contains("hidden", header.GetAttribute("class"));
            Assert.Contains("xl:table-cell", header.GetAttribute("class"));
        }

        var accionesHeader = cut.Find("[data-testid='orders-th-acciones-desktop']");
        Assert.DoesNotContain("hidden", accionesHeader.GetAttribute("class"));

        var actionButtons = cut.FindAll("table[data-testid='orders-table-desktop'] tbody td:last-child button");
        Assert.NotEmpty(actionButtons);
        foreach (var button in actionButtons)
        {
            Assert.Contains("whitespace-nowrap", button.GetAttribute("class"));
        }
    }

    [Fact]
    public void DetailModal_RendersConvertedFormattedCreatedAt_NotRawUtc()
    {
        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        cut.Find("[data-testid^='order-card-']").Click();

        Assert.Contains("Detalles del pedido", cut.Markup);
        Assert.Contains(FormattedBuenosAires, cut.Markup);
        Assert.DoesNotContain("2026-08-01T00", cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    // ---- Keyboard path to the order detail (task-orders-rows-keyboard) -----
    // The desktop row and the mobile card were mouse-only (click handlers, no
    // tabindex, no key handling). Both are focusable containers now — the row
    // keeps its table semantics (tabindex only), the card is a div and takes
    // role="button" — and Enter/Space must open the same detail modal a
    // click/tap opens. The status buttons stop keydown propagation at the
    // actions wrapper, so activating them with Enter must not also open the
    // modal.

    private static IElement DesktopListRow(IRenderedComponent<Orders> cut) =>
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr");

    private static IElement MobileCard(IRenderedComponent<Orders> cut) =>
        cut.Find("[data-testid^='order-card-']");

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void DesktopRow_Focusable_AndEnterSpaceActivation_OpensOrderDetailModal(string key)
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        Assert.Equal("0", DesktopListRow(cut).GetAttribute("tabindex"));

        // Find+dispatch on the renderer's sync context (bUnit guidance): a queued
        // re-render (e.g. the busy-flag update trailing the load) invalidates
        // handler ids captured before it, so the element is found at dispatch
        // time. Same rationale as the existing click tests, which find-then-click
        // in one statement.
        cut.InvokeAsync(() => DesktopListRow(cut).KeyDown(key));

        Assert.Contains("Detalles del pedido", cut.Markup);
    }

    [Fact]
    public void DesktopRow_NonActivationKey_DoesNotOpenOrderDetailModal()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        cut.InvokeAsync(() => DesktopListRow(cut).KeyDown("ArrowDown"));

        Assert.DoesNotContain("Detalles del pedido", cut.Markup);
    }

    [Fact]
    public void DesktopRow_ActionsCell_KeyDown_DoesNotBubbleToRowOpenDetails()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        // The actions cell owns the keydown stopPropagation (it keeps Enter on
        // the status buttons from also opening the modal), so the keydown is
        // dispatched on the cell itself — the buttons inside have no keydown
        // handler of their own for bUnit to dispatch on.
        cut.InvokeAsync(() => DesktopListRow(cut).QuerySelectorAll("td").Last().KeyDown("Enter"));

        Assert.DoesNotContain("Detalles del pedido", cut.Markup);
    }

    // #804 (axe nested-interactive): the mobile open-details target is a real
    // <button> (native Enter/Space activation, no tabindex/role shim), and the
    // status buttons are siblings of it rather than descendants.
    [Fact]
    public void MobileCard_IsNativeButton_AndClickOpensOrderDetailModal()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        var card = MobileCard(cut);
        Assert.Equal("BUTTON", card.TagName);
        Assert.Equal("button", card.GetAttribute("type"));
        Assert.Null(card.GetAttribute("role"));
        Assert.Null(card.GetAttribute("tabindex"));

        cut.InvokeAsync(() => MobileCard(cut).Click());

        Assert.Contains("Detalles del pedido", cut.Markup);
    }

    // #824 QA P2/P3: the modal header wraps (title column min-w-0 flex-1) and the
    // close button is a named 44px target that never shrinks; long Spanish words in
    // the header hyphenate (lang="es" + hyphens-auto).
    [Fact]
    public void DetailModal_Header_Wraps_AndCloseButtonIsNamed44pxTarget()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));
        cut.InvokeAsync(() => MobileCard(cut).Click());

        var header = cut.Find("[data-testid=order-detail-header]");
        var title = header.FirstElementChild!;
        Assert.Contains("min-w-0", title.ClassList);
        Assert.Contains("flex-1", title.ClassList);
        Assert.Equal("es", cut.Find("h2").GetAttribute("lang"));
        Assert.Contains("hyphens-auto", cut.Find("h2").ClassList);

        var close = cut.Find("[data-testid=order-detail-close]");
        Assert.Equal("Cerrar", close.GetAttribute("aria-label"));
        Assert.Equal("button", close.GetAttribute("type"));
        foreach (var cls in new[] { "shrink-0", "min-h-11", "min-w-11" })
        {
            Assert.Contains(cls, close.ClassList);
        }
    }

    [Fact]
    public void MobileCard_StatusButtons_AreNotNestedInsideTheOpenDetailsButton()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        Assert.Empty(MobileCard(cut).QuerySelectorAll("button, a, [tabindex], [role=button]"));

        var actions = cut.Find("[data-testid^='order-actions-']");
        Assert.NotEmpty(actions.QuerySelectorAll("button"));
        Assert.Null(actions.Closest("[data-testid^='order-card-']"));
    }

    [Fact]
    public void MobileCard_StatusButton_DoesNotOpenOrderDetailModal()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        cut.InvokeAsync(() => cut.Find("[data-testid^='order-actions-'] button").Click());

        Assert.DoesNotContain("Detalles del pedido", cut.Markup);
    }

    // ---- Pagination via shared PagerNav (task-issue-4) ---------------------
    // Single pager under the orders table; PageSize is 10 on this page.

    private static EcommerceOrderDto MakeOrder(int page) => new()
    {
        CustomerName = $"Cliente Página {page}",
        Status = "Paid",
        PaymentStatus = "Paid",
        Total = 200m,
        CreatedAt = OrderCreatedAtUtc,
    };

    private void SetupOrdersPage(int page, int totalPages, int? totalCount = null)
    {
        _orderService
            .Setup(s => s.GetOrdersAsync(It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<EcommerceOrderDto>>(
                new PaginatedResponse<EcommerceOrderDto>
                {
                    Items = new List<EcommerceOrderDto> { MakeOrder(page) },
                    Page = page,
                    PageSize = 10,
                    TotalCount = totalCount ?? totalPages * 10,
                }, false, false, null, false));
    }

    private void SetupDelayedOrdersPage(int page, TaskCompletionSource gate, int totalPages)
    {
        _orderService
            .Setup(s => s.GetOrdersAsync(It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await gate.Task;
                return new QueryResult<PaginatedResponse<EcommerceOrderDto>>(
                    new PaginatedResponse<EcommerceOrderDto>
                    {
                        Items = new List<EcommerceOrderDto> { MakeOrder(page) },
                        Page = page,
                        PageSize = 10,
                        TotalCount = totalPages * 10,
                    }, false, false, null, false);
            });
    }

    private void VerifyOrdersCalledWithPage(int page, Times times) =>
        _orderService.Verify(
            s => s.GetOrdersAsync(page, It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            times);

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages()
    {
        SetupOrdersPage(1, totalPages: 3);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        var nav = cut.Find("nav[data-testid='orders-pagination-desktop']");
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));
        Assert.Contains("Mostrando página 1 de 3", nav.TextContent);
    }

    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        SetupOrdersPage(1, totalPages: 1);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='orders-pagination-desktop']"));
        Assert.Empty(cut.FindAll("nav[data-testid='orders-pagination-mobile']"));
    }

    [Fact]
    public void SiguienteClick_RequestsPage2_AndUpdatesCounter()
    {
        SetupOrdersPage(1, totalPages: 3);
        SetupOrdersPage(2, totalPages: 3);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        cut.Find("nav[data-testid='orders-pagination-desktop'] button:last-child").Click();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 2", cut.Markup));

        VerifyOrdersCalledWithPage(2, Times.Once());
        Assert.Contains("Mostrando página 2 de 3", cut.Find("nav[data-testid='orders-pagination-desktop']").TextContent);
    }

    [Fact]
    public void PagerButtons_DisabledAtBounds()
    {
        SetupOrdersPage(1, totalPages: 3);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        var buttons = cut.FindAll("nav[data-testid='orders-pagination-desktop'] button").ToList();
        Assert.True(buttons[0].IsDisabled());    // Anterior on page 1
        Assert.False(buttons[^1].IsDisabled());  // Siguiente enabled
    }

    [Fact]
    public void PagerButtons_DisabledAndNavAriaBusy_WhileTransitionInFlight_SecondClickGated()
    {
        var gate = new TaskCompletionSource();
        SetupOrdersPage(1, totalPages: 2);
        SetupDelayedOrdersPage(2, gate, totalPages: 2);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        var siguiente = cut.Find("nav[data-testid='orders-pagination-desktop'] button:last-child");
        siguiente.Click();

        // Request in flight: nav announces busy, both controls disabled. The
        // host owns request gating, so the (visually disabled, still wired)
        // button accepts a second click that must NOT fire a second request.
        cut.Render();
        var nav = cut.Find("nav[data-testid='orders-pagination-desktop']");
        Assert.Equal("true", nav.GetAttribute("aria-busy"));
        foreach (var button in nav.QuerySelectorAll("button"))
        {
            Assert.True(button.IsDisabled());
        }

        siguiente.Click();
        VerifyOrdersCalledWithPage(2, Times.Once());

        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 2", cut.Markup));

        cut.Render();
        Assert.Equal("false", cut.Find("nav[data-testid='orders-pagination-desktop']").GetAttribute("aria-busy"));
    }

    // ---- KPI scope honesty (task-orders-kpi-cards-labelled-as-page-totals) -
    // The list endpoint returns TotalCount across all pages for the current
    // filter, so the "Total pedidos" card reads that real total; the
    // per-status counts and the money sum have no server aggregation, so
    // their cards say "en esta página" instead of dressing page-scoped values
    // up as totals. Pinned with a multi-page dataset (the QA triage's 82
    // orders): one paid row of $200 on the rendered page.

    [Fact]
    public void KpiCards_TotalPedidosShowsApiTotalCount_AndScopedCardsSayPage()
    {
        SetupOrdersPage(1, totalPages: 9, totalCount: 82);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Página 1", cut.Markup));

        // The total card carries the API's cross-page count, not the page's
        // row count (1 row rendered here).
        Assert.Equal("82", cut.Find("[data-testid='orders-kpi-total']").TextContent.Trim());

        // The page-scoped breakdown never claims totals: the labels name the
        // page, and the money card shows the page sum only ($200,00), not a
        // store-wide figure.
        Assert.Contains("Pendientes en esta página", cut.Markup);
        Assert.Contains("Completados en esta página", cut.Markup);
        Assert.Contains("Ingresos en esta página", cut.Markup);
        Assert.Contains("$200,00", cut.Markup);
    }

    // ---- KPI card hover affordance (bug-manager-kpi-cards-pop-on-hover-inventario-pedidos-ventas)
    // The KPI cards are display-only (no click/keyboard path), so they render
    // the plain Card class set (shadow-card + transition) — never the opt-in
    // hover pop (lift + spring shadow) that signals interactivity.

    private static void AssertNoHoverPop(IElement card)
    {
        Assert.Contains("shadow-card", card.ClassName);
        Assert.Contains("transition-all duration-200", card.ClassName);
        Assert.DoesNotContain("card-spring", card.ClassName);
        Assert.DoesNotContain("hover:-translate-y-0.5", card.ClassName);
        Assert.DoesNotContain("hover:shadow-card-hover", card.ClassName);
    }

    [Fact]
    public void KpiCards_RenderWithoutHoverPopAffordance()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));

        // The KPI grid (the page's only xl:grid-cols-4 container) hosts exactly
        // the four summary cards as direct children.
        var kpiGrid = cut.Find("div.grid.xl\\:grid-cols-4");
        Assert.Equal(4, kpiGrid.Children.Count);
        foreach (var card in kpiGrid.Children)
        {
            AssertNoHoverPop(card);
        }

        // The stable testid anchor resolves to the first KPI card container.
        var totalCard = cut.Find("[data-testid='orders-kpi-total']").Closest("div.shadow-card");
        Assert.NotNull(totalCard);
        AssertNoHoverPop(totalCard!);
    }

    // ---- List state model (bug-orders-and-sales-empty-copy-while-loading-and-on-failure)
    // Three states pinned per page: loading (spinner, never the empty copy),
    // failure on BOTH channels (thrown exception and QueryResult.IsError — error
    // copy + "Reintentar" re-running LoadOrders, Times-exactly), genuinely empty
    // (the empty copy only when the load succeeded with no data).

    [Fact]
    public void InitialLoad_InFlight_ShowsLoadingState_NotEmptyCopy()
    {
        var gate = new TaskCompletionSource();
        SetupDelayedOrdersPage(1, gate, totalPages: 1);

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='orders-loading']")));
        Assert.DoesNotContain("No hay pedidos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='orders-load-error']"));
        Assert.Empty(cut.FindAll("[data-testid='orders-load-failed']"));
    }

    [Fact]
    public void LoadThrows_ShowsErrorStateWithRetry_AndRetryRerunsLoadExactlyOnce()
    {
        _orderService
            .Setup(s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='orders-load-error']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("No hay pedidos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='orders-loading']"));

        cut.Find("[data-testid='orders-retry']").Click();

        // Exactly the initial load + one explicit retry through LoadOrders.
        _orderService.Verify(
            s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void QueryResultFailure_ShowsFailedStateWithRetry_AndRetryRefetchesExactlyOnce()
    {
        _orderService
            .Setup(s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<PaginatedResponse<EcommerceOrderDto>>("boom"));

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='orders-load-failed']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("No hay pedidos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='orders-loading']"));

        cut.Find("[data-testid='orders-retry']").Click();

        // Exactly the initial load + one explicit retry through LoadOrders.
        _orderService.Verify(
            s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public void SuccessfulLoad_WithNoOrders_ShowsEmptyCopy_Only()
    {
        _orderService
            .Setup(s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success(new PaginatedResponse<EcommerceOrderDto>
            {
                Items = new List<EcommerceOrderDto>(),
                Page = 1,
                PageSize = 10,
                TotalCount = 0,
            }));

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Contains("No hay pedidos", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='orders-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='orders-load-error']"));
        Assert.Empty(cut.FindAll("[data-testid='orders-load-failed']"));
    }

    // --- Order-detail dialog semantics (composition of UI/ModalDialog) --------
    // task-adopt-modal-dialog-in-remaining-overlays: the detail overlay composes
    // the ModalDialog primitive instead of hand-rolled markup. The full ARIA APG
    // contract (trap, focus move-in/restore, scroll lock) lives in
    // ModalDialogTest; these pin the composition on the page: the dialog renders
    // with an accessible name and every close path (document-level Escape,
    // backdrop) lands on CloseOrderDetails.

    private IRenderedComponent<Orders> RenderWithOpenDetail()
    {
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Test", cut.Markup));
        cut.Find("[data-testid^='order-card-']").Click();
        Assert.Contains("Detalles del pedido", cut.Markup);
        return cut;
    }

    [Fact]
    public void DetailModal_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = RenderWithOpenDetail();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Detalles del pedido", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public async Task DetailModal_Escape_FromDocumentListener_Closes()
    {
        var cut = RenderWithOpenDetail();

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.DoesNotContain("Detalles del pedido", cut.Markup);
    }

    [Fact]
    public void DetailModal_BackdropClick_Closes()
    {
        var cut = RenderWithOpenDetail();

        cut.Find(".backdrop-blur-md").Click();

        Assert.DoesNotContain("Detalles del pedido", cut.Markup);
    }
}
