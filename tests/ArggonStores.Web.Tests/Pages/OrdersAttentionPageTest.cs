using ArggonStores.Web.Models;
using System.Globalization;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

// #758: "Necesita atención" filter + badge, the order banner with every MP payment id and
// amount, "Marcar como resuelto" (Manager only) and the Refunded badge.
public class OrdersAttentionPageTest : BunitContext
{
    private readonly Mock<IOrderService> _orderService = new();
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IStoreAccessState> _storeAccess = new();

    public OrdersAttentionPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _authState.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        _authState.SetupGet(a => a.IsManager).Returns(true);
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_orderService.Object);
        // 973 S2b follow-up: the Orders page gates its writes on the access state.
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);
        Services.AddSingleton(_storeAccess.Object);

        var zone = new Mock<IDateTimeZoneService>();
        zone.Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeZoneInfo.Utc);
        zone.Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, _) =>
                utc.ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture));
        Services.AddSingleton(zone.Object);

        _orderService.Setup(s => s.GetAttentionCountAsync(It.IsAny<CancellationToken>())).ReturnsAsync(3);
    }

    private static QueryResult<PaginatedResponse<EcommerceOrderDto>> Page(params EcommerceOrderDto[] orders) =>
        new(new PaginatedResponse<EcommerceOrderDto>
        {
            Items = orders.ToList(),
            Page = 1,
            PageSize = 10,
            TotalCount = orders.Length,
        }, false, false, null, false);

    private static EcommerceOrderDto CancelledPaidOrder() => new()
    {
        Id = Guid.NewGuid(),
        CustomerName = "Cliente Reembolso",
        OrderToken = "tok-758",
        Status = "Cancelled",
        PaymentStatus = "Paid",
        Total = 20000m,
        CreatedAt = new DateTimeOffset(2026, 10, 23, 12, 0, 0, TimeSpan.Zero),
        AttentionReason = "RefundRequired",
        NeedsAttention = true,
        AttentionRaisedAt = new DateTimeOffset(2026, 10, 23, 12, 5, 0, TimeSpan.Zero),
        Payments =
        [
            new OrderPaymentDto { PaymentId = "111", Amount = 20000m, Status = "Paid", ProviderStatus = "approved" },
            new OrderPaymentDto { PaymentId = "222", Amount = 20000m, Status = "Paid", ProviderStatus = "approved" },
        ],
    };

    private void SetupList(params EcommerceOrderDto[] orders) =>
        _orderService
            .Setup(s => s.GetOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Page(orders));

    [Fact]
    public void AttentionFilter_ShowsStoreCountBadge()
    {
        SetupList();

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Equal("3", cut.Find("[data-testid='orders-attention-count']").TextContent.Trim()));
        var filter = cut.Find("[data-testid='orders-attention-filter']");
        Assert.Contains("Necesita atención", filter.TextContent);
        Assert.Equal("false", filter.GetAttribute("aria-pressed"));
    }

    [Fact]
    public void AttentionFilter_HidesBadgeWhenCountIsZero()
    {
        SetupList();
        _orderService.Setup(s => s.GetAttentionCountAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='orders-attention-filter']")));
        Assert.Empty(cut.FindAll("[data-testid='orders-attention-count']"));
    }

    [Fact]
    public void AttentionFilter_Click_LoadsNeedsAttentionOrders()
    {
        SetupList();
        var flagged = CancelledPaidOrder();
        _orderService
            .Setup(s => s.GetNeedsAttentionOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Page(flagged));

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='orders-attention-filter']"));
        cut.Find("[data-testid='orders-attention-filter']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        Assert.Equal("true", cut.Find("[data-testid='orders-attention-filter']").GetAttribute("aria-pressed"));
        Assert.Contains("min-h-11", cut.Find("[data-testid='orders-attention-filter']").ClassList);
        Assert.Equal("Reembolso pendiente", cut.Find($"[data-testid='order-attention-badge-desktop-{flagged.Id}']").TextContent.Trim());
        Assert.Equal("Reembolso pendiente", cut.Find($"[data-testid='order-attention-badge-mobile-{flagged.Id}']").TextContent.Trim());
        _orderService.Verify(s => s.GetNeedsAttentionOrdersAsync(1, It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Detail_CancelledWithPaidPayment_ShowsBannerWithEveryPaymentIdAndArsAmount()
    {
        var flagged = CancelledPaidOrder();
        SetupList(flagged);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.WaitForAssertion(() => Assert.Contains("Pagos en Mercado Pago:", cut.Markup));

        var banner = cut.Find("[data-testid='order-attention-banner']");
        // Designer P3-2: static content, no live role announced over the dialog name.
        Assert.Null(banner.GetAttribute("role"));
        Assert.Contains("Pedido cancelado con pago aprobado: reembolsalo en Mercado Pago.", banner.TextContent);
        Assert.Contains("$20.000,00", cut.Find("[data-testid='order-attention-payment-111']").TextContent);
        Assert.Contains("N.º 222", cut.Find("[data-testid='order-attention-payment-222']").TextContent);
        Assert.Contains("$20.000,00", cut.Find("[data-testid='order-attention-payment-222']").TextContent);
    }

    [Fact]
    public void Detail_Resolve_CallsApiAndHidesBanner()
    {
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(flagged with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow });

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='order-attention-banner']")));
        // Designer P1-3: role=status toast and focus moved to the dialog heading.
        var toast = cut.Find("[data-testid='order-attention-toast']");
        Assert.Equal("status", toast.GetAttribute("role"));
        Assert.Contains("Pedido marcado como resuelto", toast.TextContent);
        Assert.Equal("-1", cut.Find("h2").GetAttribute("tabindex"));
        JSInterop.VerifyFocusAsyncInvoke();
        // #790 P2-1: the button names the flag it displayed.
        _orderService.Verify(s => s.ResolveAttentionAsync(flagged.Id, "RefundRequired", flagged.AttentionRaisedAt!.Value, It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // 973 S2b follow-up: attention resolve is a CatalogMutate write — no button,
    // no stock picker, and the banner (read-only info) still renders.
    [Fact]
    public void ReadOnly_Detail_HidesAttentionResolve()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        var flagged = CancelledPaidOrder() with
        {
            Status = "Paid",
            AttentionReason = "PartialRefund",
            Items =
            [
                new EcommerceOrderItemDto
                {
                    Id = Guid.NewGuid(),
                    ProductId = Guid.NewGuid(),
                    ProductName = "Leche",
                    Quantity = 3m,
                    QuantityRestored = 0m,
                    UnitPrice = 1000m,
                    LineTotal = 3000m,
                },
            ],
        };
        SetupList(flagged);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        cut.WaitForAssertion(() => Assert.Contains("Pagos en Mercado Pago:", cut.Markup));
        Assert.NotNull(cut.Find("[data-testid='order-attention-banner']"));
        Assert.NotNull(cut.Find("[data-testid='order-attention-payment-111']"));
        Assert.NotNull(cut.Find("[data-testid='order-attention-payment-222']"));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-resolve']"));
        Assert.Empty(cut.FindAll("[data-testid='order-partial-refund-stock-picker']"));

        // The banner must not instruct the manager to use the hidden controls.
        var banner = cut.Find("[data-testid='order-attention-banner']").TextContent;
        Assert.Contains("modo restringido", banner);
        Assert.DoesNotContain("elegí qué reponer", banner);
        Assert.DoesNotContain("Marcar como resuelto", banner);
        _orderService.Verify(s => s.ResolveAttentionAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTimeOffset>(),
            It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Detail_ResolveFails_ShowsVoseoError_KeepsBanner()
    {
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("409"));

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Actualizá el pedido e intentá de nuevo.", cut.Find("[data-testid='order-attention-resolve-error']").TextContent));
        Assert.NotNull(cut.Find("[data-testid='order-attention-banner']"));
    }

    [Fact]
    public void Detail_ResolveConflict_ShowsRefreshVoseoMessage_KeepsBanner()
    {
        // #790 P2-1: a 409 means the flag changed since it was displayed.
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(409, "La alerta del pedido cambió.", "Conflict"));

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "La alerta de este pedido cambió mientras la veías. Actualizá el pedido para ver la alerta actual antes de resolverla.",
            cut.Find("[data-testid='order-attention-resolve-error']").TextContent.Trim()));
        Assert.NotNull(cut.Find("[data-testid='order-attention-banner']"));
    }

    [Theory]
    [InlineData("ChargedBack", "info", "bg-primary-fixed", "info")]
    [InlineData("Refunded", "info", "bg-primary-fixed", "info")]
    [InlineData("DoubleCharge", "danger", "bg-error-container", "error")]
    [InlineData("RefundRequired", "danger", "bg-error-container", "error")]
    [InlineData("InMediation", "warning", "bg-warning-container", "warning")]
    [InlineData("PartialRefund", "info", "bg-primary-fixed", "info")]
    public void Detail_BannerSeverity_FollowsReason(string reason, string severity, string bgClass, string icon)
    {
        // QA (#790): danger / warning / info banners, with AA-contrast token pairs.
        SetupList(CancelledPaidOrder() with { AttentionReason = reason });

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        var banner = cut.Find("[data-testid='order-attention-banner']");
        Assert.Equal(severity, banner.GetAttribute("data-severity"));
        Assert.Contains(bgClass, banner.ClassList);
        Assert.Equal(icon, banner.QuerySelector(".material-symbols-outlined")!.TextContent.Trim());
    }

    [Fact]
    public void Detail_ResolveButton_IsAtLeast44pxTall()
    {
        // QA (#790): touch target of at least 44px (min-h-11 = 2.75rem).
        SetupList(CancelledPaidOrder());

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        Assert.Contains("min-h-11", cut.Find("[data-testid='order-attention-resolve']").ClassList);
        // Pedidos P3: the button sits inside a hyphens-auto banner; "Mar-car"/"re-suelto" must not hyphenate.
        Assert.Contains("hyphens-none", cut.Find("[data-testid='order-attention-resolve']").ClassList);
    }

    [Fact]
    public void Detail_ResolveInFlight_ChangesLabel_AriaBusy_ErrorIsAlert()
    {
        // Designer P2-1.
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        var pending = new TaskCompletionSource<EcommerceOrderDto?>();
        _orderService
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()))
            .Returns(pending.Task);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        var busy = cut.Find("[data-testid='order-attention-resolve']");
        Assert.Equal("true", busy.GetAttribute("aria-busy"));
        Assert.Contains("Marcando como resuelto…", busy.TextContent);
        Assert.True(busy.HasAttribute("disabled"));

        pending.SetException(new HttpRequestException("boom"));
        cut.WaitForAssertion(() => Assert.Equal("alert", cut.Find("[data-testid='order-attention-resolve-error']").GetAttribute("role")));
        Assert.Equal("false", cut.Find("[data-testid='order-attention-resolve']").GetAttribute("aria-busy"));
    }

    [Fact]
    public void Filter_AccessibleName_IncludesCount()
    {
        // Designer P3-1.
        SetupList(CancelledPaidOrder());
        _orderService.Setup(s => s.GetAttentionCountAsync(It.IsAny<CancellationToken>())).ReturnsAsync(7);

        var cut = Render<Orders>();

        cut.WaitForAssertion(() => Assert.Equal("Necesita atención, 7 pedidos", cut.Find("[data-testid='orders-attention-filter']").GetAttribute("aria-label")));
        Assert.Equal("Necesita atención, 1 pedido", OrderAttentionDisplay.GetFilterLabel(1));
    }

    [Fact]
    public void Layout_WrapsAndBreaksLongIds_DesktopBadgeOnOneLine()
    {
        // Designer P1-1/P1-2/P3-3: class contract (bUnit has no layout engine; the
        // screenshots in the UX gate cover the rendered result).
        var flagged = CancelledPaidOrder();
        SetupList(flagged);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        var header = cut.Find("h1").ParentElement!.ParentElement!;
        Assert.Contains("flex-wrap", header.ClassList);
        Assert.Contains("flex-wrap", cut.Find("[data-testid='orders-attention-filter']").ParentElement!.ClassList);
        Assert.Contains("whitespace-nowrap", cut.Find($"[data-testid='order-attention-badge-desktop-{flagged.Id}']").ClassList);
        // #843 designer gate: one-line table pills only fit if the Estado column is wide
        // enough. w-[7rem] left 88px of content for a 124px status pill and a 142px
        // attention badge, which painted 42px past the cell border into Pago/Total.
        var estadoHeader = cut.FindAll("table[data-testid='orders-table-desktop'] thead th")[2];
        Assert.Contains("w-[10rem]", estadoHeader.ClassList);

        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        var banner = cut.Find("[data-testid='order-attention-banner']");
        Assert.Contains("min-w-0", banner.ClassList);
        Assert.Contains("[overflow-wrap:anywhere]", cut.Find("[data-testid='order-attention-payment-111'] .font-mono").ClassList);
        // Designer round 2 P1: the icon font class sets display on the icon itself, so the
        // below-sm hide lives on a wrapper; overflow-wrap:anywhere only on the mono id, so the
        // headline and the button wrap by words; tighter padding below sm.
        var iconWrapper = cut.Find("[data-testid='order-attention-icon']");
        Assert.Contains("hidden", iconWrapper.ClassList);
        Assert.Contains("sm:inline-flex", iconWrapper.ClassList);
        Assert.DoesNotContain("material-symbols-outlined", iconWrapper.ClassList);
        Assert.DoesNotContain("[overflow-wrap:anywhere]", banner.ClassList);
        Assert.All(banner.QuerySelectorAll("[class*='overflow-wrap:anywhere']"), e => Assert.Contains("font-mono", e.ClassList));
        Assert.Contains("p-3", banner.ClassList);
        Assert.Contains("sm:p-4", banner.ClassList);
        var resolve = cut.Find("[data-testid='order-attention-resolve']");
        Assert.Contains("whitespace-normal", resolve.ClassList);
        Assert.Contains("break-normal", resolve.ClassList);
        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("order-attention-banner", dialog.GetAttribute("aria-describedby"));
        Assert.Equal("order-attention-banner", banner.Id);
        Assert.Contains("p-4", dialog.ClassList);
        Assert.Contains("sm:p-6", dialog.ClassList);
        Assert.Contains("max-w-full", cut.Find("[data-testid='orders-attention-filter']").ClassList);
    }

    [Fact]
    public void MobileCard_PillsWrapInsteadOfForcingTheCardWider()
    {
        // #843 designer gate: at 360px/200% text the phone card has ~198px of content.
        // A shrink-0/nowrap status pill is ~247px and the "Reembolso pendiente" badge
        // ~283px, so they painted 16/52px past the card and scrolled `main` sideways.
        // Both phone pills now opt out of the one-line hold and wrap by words instead
        // (hyphens-none still forbids hyphenation); the desktop table keeps one-line
        // pills because its Estado column is wide enough.
        var flagged = CancelledPaidOrder();
        SetupList(flagged);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));

        var card = cut.Find($"[data-testid='order-card-{flagged.Id}']");
        var statusPill = card.QuerySelectorAll("span").First(s => s.TextContent.Trim() == "Anulada");
        Assert.Contains("max-w-full", statusPill.ClassList);
        Assert.Contains("hyphens-none", statusPill.ClassList);
        Assert.DoesNotContain("whitespace-nowrap", statusPill.ClassList);
        Assert.DoesNotContain("shrink-0", statusPill.ClassList);

        var mobileBadge = cut.Find($"[data-testid='order-attention-badge-mobile-{flagged.Id}']");
        Assert.Contains("max-w-full", mobileBadge.ClassList);
        Assert.Contains("hyphens-none", mobileBadge.ClassList);
        Assert.DoesNotContain("whitespace-nowrap", mobileBadge.ClassList);
        Assert.DoesNotContain("shrink-0", mobileBadge.ClassList);
    }

    [Fact]
    public void Detail_Cashier_SeesBannerButNoResolveButton()
    {
        _authState.SetupGet(a => a.IsManager).Returns(false);
        SetupList(CancelledPaidOrder());

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        Assert.NotNull(cut.Find("[data-testid='order-attention-banner']"));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-resolve']"));
    }

    [Theory]
    [InlineData("Refunded", "Reembolso")]
    [InlineData("ChargedBack", "Contracargo")]
    public void Detail_RefundedOrder_ShowsReembolsadoBadgeReasonAndStockRestore(string reason, string label)
    {
        var refunded = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = "Cliente Devuelto",
            Status = "Refunded",
            PaymentStatus = "Refunded",
            Total = 1500m,
            CreatedAt = DateTimeOffset.UtcNow,
            AttentionReason = reason,
            NeedsAttention = true,
            StockRestoredAt = new DateTimeOffset(2026, 10, 23, 15, 0, 0, TimeSpan.Zero),
        };
        SetupList(refunded);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Devuelto", cut.Markup));
        // Status cell only (the payment column legitimately says "Reembolsado" for the payment).
        var row = cut.FindAll("table[data-testid='orders-table-desktop'] tbody tr td")[2].TextContent;
        // Designer P2-3: "Reembolsado" once per row; Contracargo still gets its pill.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(row, "Reembolsado"));
        Assert.Equal(reason == "ChargedBack" ? 1 : 0, cut.FindAll($"[data-testid='order-attention-badge-desktop-{refunded.Id}']").Count);
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        var info = cut.Find("[data-testid='order-refunded-info']");
        Assert.Contains("Reembolsado", info.TextContent);
        // Pedidos P3: the status pill stays on one line and never shrinks/hyphenates.
        var pill = info.QuerySelector("span.rounded-full")!;
        Assert.Equal("Reembolsado", pill.TextContent.Trim());
        foreach (var c in new[] { "whitespace-nowrap", "shrink-0", "hyphens-none" }) Assert.Contains(c, pill.ClassList);
        Assert.Contains($"Motivo: {label}", info.TextContent);
        Assert.Contains("Stock repuesto automáticamente", cut.Find("[data-testid='order-stock-restored']").TextContent);
        // A refunded order offers no Cancel action.
        Assert.DoesNotContain("Cancelar", cut.Find("table[data-testid='orders-table-desktop'] tbody tr").TextContent);
    }

    [Theory]
    [InlineData("InMediation", "En mediación")]
    [InlineData("PartialRefund", "Reembolso parcial")]
    [InlineData("DoubleCharge", "Cobro duplicado")]
    [InlineData("SomethingNew", "Necesita atención")]
    public void BadgeLabels_CoverEveryReason(string reason, string expected)
    {
        Assert.Equal(expected, OrderAttentionDisplay.GetBadgeLabel(reason));
        Assert.False(string.IsNullOrWhiteSpace(OrderAttentionDisplay.GetBannerMessage(reason)));
    }

    [Theory]
    [InlineData("Refunded", "Refunded", "Pago reembolsado en Mercado Pago. El pedido pasó a «Reembolsado» y el stock se repuso.")]
    [InlineData("ChargedBack", "Refunded", "Contracargo: el cliente desconoció el pago en Mercado Pago. El pedido pasó a «Reembolsado» y el stock se repuso.")]
    [InlineData("Refunded", "Paid", "Pago reembolsado en Mercado Pago. El pedido sigue en «Pagada» porque otro pago lo cubre; el stock no cambió.")]
    [InlineData("ChargedBack", "Paid", "Contracargo: el cliente desconoció un pago en Mercado Pago. El pedido sigue en «Pagada» porque otro pago lo cubre; el stock no cambió.")]
    [InlineData("Refunded", "Fulfilled", "Pago reembolsado en Mercado Pago. El pedido ya estaba en «Completada»: no cambió de estado ni se repuso stock. Revisalo a mano.")]
    [InlineData("ChargedBack", "Fulfilled", "Contracargo: el cliente desconoció un pago en Mercado Pago. El pedido ya estaba en «Completada»: no cambió de estado ni se repuso stock. Revisalo a mano.")]
    [InlineData("Refunded", "Cancelled", "Pago reembolsado en Mercado Pago. El pedido ya estaba en «Anulada», así que no cambia de estado. No hace falta hacer nada más.")]
    [InlineData("ChargedBack", "Cancelled", "Contracargo: el cliente desconoció un pago en Mercado Pago. El pedido ya estaba en «Anulada», así que no cambia de estado; revisá el reclamo en Mercado Pago.")]
    [InlineData("Refunded", "PendingPayment", "Pago reembolsado en Mercado Pago. Revisá el estado del pedido.")]
    [InlineData("ChargedBack", "PendingPayment", "Contracargo: el cliente desconoció el pago en Mercado Pago. Revisá el pedido.")]
    public void BannerMessage_RefundCopy_DependsOnOrderStatus(string reason, string status, string expected)
    {
        var message = OrderAttentionDisplay.GetBannerMessage(reason, status);

        Assert.Equal(expected, message);
        if (status != "Refunded")
        {
            Assert.DoesNotContain("Reembolsado", message);
            Assert.DoesNotContain("stock se repuso", message);
        }
    }

    [Theory]
    [InlineData("Refunded", "Cancelled", "Anulada", "No hace falta hacer nada más.")]
    [InlineData("ChargedBack", "Cancelled", "Anulada", "revisá el reclamo en Mercado Pago.")]
    [InlineData("Refunded", "PendingPayment", "Pendiente de pago", "Revisá el estado del pedido.")]
    [InlineData("ChargedBack", "PendingPayment", "Pendiente de pago", "Revisá el pedido.")]
    public void Detail_ReversalOnNonRefundedOrder_BannerNeverClaimsReembolsado(string reason, string status, string customer, string expectedEnd)
    {
        var order = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = $"Cliente {customer}",
            Status = status,
            PaymentStatus = "Refunded",
            Total = 1500m,
            CreatedAt = DateTimeOffset.UtcNow,
            AttentionReason = reason,
            NeedsAttention = true,
        };
        SetupList(order);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains($"Cliente {customer}", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        var message = cut.Find("#order-attention-message").TextContent;
        Assert.EndsWith(expectedEnd, message);
        Assert.DoesNotContain("Reembolsado", message);
    }

    [Fact]
    public void Detail_PaidOrderWithRefundedDuplicate_BannerSaysStillPaid()
    {
        var paid = new EcommerceOrderDto
        {
            Id = Guid.NewGuid(),
            CustomerName = "Cliente Duplicado",
            Status = "Paid",
            PaymentStatus = "Paid",
            Total = 1500m,
            CreatedAt = DateTimeOffset.UtcNow,
            AttentionReason = "Refunded",
            NeedsAttention = true,
        };
        SetupList(paid);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Duplicado", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        var message = cut.Find("#order-attention-message").TextContent;
        Assert.Contains("sigue en «Pagada»", message);
        Assert.DoesNotContain("Reembolsado", message);
    }

    [Fact]
    public void ResolvedFlag_ShowsNoBadge()
    {
        var resolved = CancelledPaidOrder() with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow };
        SetupList(resolved);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));

        Assert.Empty(cut.FindAll($"[data-testid='order-attention-badge-desktop-{resolved.Id}']"));
    }

    // #792: an older count response that lands after a newer one must not overwrite the badge.
    [Fact]
    public void AttentionCount_OutOfOrderResponses_KeepNewestCount()
    {
        SetupList(CancelledPaidOrder());
        _orderService
            .Setup(s => s.GetNeedsAttentionOrdersAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Page(CancelledPaidOrder()));
        var first = new TaskCompletionSource<int>();
        var second = new TaskCompletionSource<int>();
        _orderService.SetupSequence(s => s.GetAttentionCountAsync(It.IsAny<CancellationToken>()))
            .Returns(first.Task)
            .Returns(second.Task);

        var cut = Render<Orders>();
        cut.Find("[data-testid='orders-attention-filter']").Click();

        cut.InvokeAsync(() => second.SetResult(5));
        cut.WaitForAssertion(() => Assert.Equal("5", cut.Find("[data-testid='orders-attention-count']").TextContent.Trim()));

        cut.InvokeAsync(() => first.SetResult(9));
        cut.WaitForAssertion(() => Assert.Equal("5", cut.Find("[data-testid='orders-attention-count']").TextContent.Trim()));
        _orderService.Verify(s => s.GetAttentionCountAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    // #792: the list load awaits the count with it, so the list still renders once both finish.
    [Fact]
    public void LoadOrders_WaitsForCountAndList_ThenRendersBoth()
    {
        SetupList(CancelledPaidOrder());
        var count = new TaskCompletionSource<int>();
        _orderService.Setup(s => s.GetAttentionCountAsync(It.IsAny<CancellationToken>())).Returns(count.Task);

        var cut = Render<Orders>();
        // The list waits for the count (Task.WhenAll): nothing from the list renders yet.
        Assert.Empty(cut.FindAll("[data-testid='orders-attention-count']"));
        Assert.DoesNotContain("Cliente Reembolso", cut.Markup);

        cut.InvokeAsync(() => count.SetResult(4));
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("4", cut.Find("[data-testid='orders-attention-count']").TextContent.Trim());
            Assert.Contains("Cliente Reembolso", cut.Markup);
        });
    }

    [Fact]
    public void Detail_ShowsFullAttentionHistory_WithResolverOnlyWhenReturned()
    {
        // #783: every raise and resolve, oldest first. The API only returns the resolver to
        // store admins; the page renders it only when present.
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService.Setup(s => s.GetAttentionHistoryAsync(flagged.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new OrderAttentionHistoryDto { Event = "Raised", Reason = "DoubleCharge", PaymentId = "111", At = new DateTimeOffset(2026, 10, 23, 12, 1, 0, TimeSpan.Zero) },
                new OrderAttentionHistoryDto { Event = "Resolved", Reason = "DoubleCharge", At = new DateTimeOffset(2026, 10, 23, 12, 3, 0, TimeSpan.Zero), ResolvedByName = "Ana Admin" },
                new OrderAttentionHistoryDto { Event = "Raised", Reason = "RefundRequired", PaymentId = "222", At = new DateTimeOffset(2026, 10, 23, 12, 5, 0, TimeSpan.Zero) },
            ]);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid='order-attention-history-entry']").Count));
        var entries = cut.FindAll("[data-testid='order-attention-history-entry']");
        Assert.Equal(new[] { "Raised", "Resolved", "Raised" }, entries.Select(e => e.GetAttribute("data-event")));
        Assert.Contains("Cobro duplicado", entries[0].TextContent);
        Assert.Contains("Pago N.º 111", entries[0].TextContent);
        Assert.Contains("por Ana Admin", entries[1].TextContent);
        Assert.Contains("Reembolso pendiente", entries[2].TextContent);
        Assert.Single(cut.FindAll("[data-testid='order-attention-history-resolved-by']"));
    }

    [Fact]
    public void Detail_OrderWithoutAttention_DoesNotFetchHistory()
    {
        var plain = CancelledPaidOrder() with { AttentionReason = "None", NeedsAttention = false, AttentionRaisedAt = null };
        SetupList(plain);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        Assert.Empty(cut.FindAll("[data-testid='order-attention-history']"));
        _orderService.Verify(s => s.GetAttentionHistoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Detail_HistoryLoadFails_ShowsVisibleErrorLine()
    {
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService.Setup(s => s.GetAttentionHistoryAsync(flagged.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"));

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        cut.WaitForAssertion(() => Assert.Contains(
            "No se pudo cargar el historial de alertas.",
            cut.Find("[data-testid='order-attention-history-error']").TextContent));
        // #897: the error keeps the section heading for context.
        Assert.Contains("Historial de alertas", cut.Find("[data-testid='order-attention-history'] h3").TextContent);
    }

    [Fact]
    public void Detail_HistoryLoadFails_RetryReloadsHistory()
    {
        // #897: "Reintentar" re-runs the same history load.
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService.SetupSequence(s => s.GetAttentionHistoryAsync(flagged.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"))
            .ReturnsAsync([new OrderAttentionHistoryDto { Event = "Raised", Reason = "DoubleCharge", At = DateTimeOffset.UtcNow }]);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='order-attention-history-error']")));

        var retry = cut.Find("[data-testid='order-attention-history-retry']");
        Assert.Equal("Reintentar", retry.TextContent.Trim());
        Assert.Contains("min-h-11", retry.ClassName);
        retry.Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='order-attention-history-entry']")));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-history-error']"));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-history-retry']"));
    }

    private IRenderedComponent<Orders> OpenFlaggedWithHistory(EcommerceOrderDto flagged, List<OrderAttentionHistoryDto> history)
    {
        SetupList(flagged);
        _orderService.Setup(s => s.GetAttentionHistoryAsync(flagged.Id, It.IsAny<CancellationToken>())).ReturnsAsync(history);
        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        return cut;
    }

    [Fact]
    public void Detail_HistoryAtCap_ShowsLatestEntriesHint()
    {
        // #851 (QA P3): a full page means older rows may be hidden.
        var at = new DateTimeOffset(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, OrderAttentionHistoryDto.Limit)
            .Select(i => new OrderAttentionHistoryDto { Event = "Raised", Reason = "DoubleCharge", At = at.AddMinutes(-i) })
            .ToList();

        var cut = OpenFlaggedWithHistory(CancelledPaidOrder(), rows);

        cut.WaitForAssertion(() => Assert.Contains(
            "Mostrando las últimas 200 entradas.",
            cut.Find("[data-testid='order-attention-history-capped']").TextContent));
    }

    [Fact]
    public void Detail_HistoryBelowCap_HasNoLatestEntriesHint()
    {
        var cut = OpenFlaggedWithHistory(CancelledPaidOrder(),
            [new OrderAttentionHistoryDto { Event = "Raised", Reason = "DoubleCharge", At = DateTimeOffset.UtcNow }]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='order-attention-history-entry']")));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-history-capped']"));
    }

    [Fact]
    public void Detail_ResolverUserDeleted_ShowsFallbackLabel()
    {
        // #851 (QA P4): Managers get the resolver id; with no name the user no longer exists.
        var cut = OpenFlaggedWithHistory(CancelledPaidOrder(),
            [new OrderAttentionHistoryDto { Event = "Resolved", Reason = "DoubleCharge", At = DateTimeOffset.UtcNow, ResolvedByUserId = Guid.NewGuid() }]);

        cut.WaitForAssertion(() => Assert.Contains(
            "por un usuario eliminado",
            cut.Find("[data-testid='order-attention-history-resolved-by']").TextContent));
    }

    [Fact]
    public void Detail_ResolvedWithoutAdminFields_ShowsNoResolver()
    {
        // Cashiers get neither id nor name: no resolver label, not the deleted-user fallback.
        var cut = OpenFlaggedWithHistory(CancelledPaidOrder(),
            [new OrderAttentionHistoryDto { Event = "Resolved", Reason = "DoubleCharge", At = DateTimeOffset.UtcNow }]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='order-attention-history-entry']")));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-history-resolved-by']"));
    }

    [Fact]
    public void Detail_FlagWithEmptyHistory_ExplainsHistoryStartsLater()
    {
        // #851 (QA P4): a flag raised before the history table existed has no rows.
        var cut = OpenFlaggedWithHistory(CancelledPaidOrder(), []);

        cut.WaitForAssertion(() => Assert.Contains(
            "Esta alerta es anterior al historial, así que no tiene entradas.",
            cut.Find("[data-testid='order-attention-history-empty']").TextContent));
        // #897: the empty state sits inside the section, under its heading.
        Assert.NotNull(cut.Find("[data-testid='order-attention-history'] [data-testid='order-attention-history-empty']"));
        Assert.Contains("Historial de alertas", cut.Find("[data-testid='order-attention-history'] h3").TextContent);
    }

    [Fact]
    public void Detail_HistoryReloadSucceeds_ClearsStaleError()
    {
        // #851 (QA P4): the first load fails; the reload after resolving succeeds.
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService.SetupSequence(s => s.GetAttentionHistoryAsync(flagged.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"))
            .ReturnsAsync([new OrderAttentionHistoryDto { Event = "Resolved", Reason = "RefundRequired", At = DateTimeOffset.UtcNow, ResolvedByName = "Ana Admin" }]);
        _orderService
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<string>(), It.IsAny<DateTimeOffset>(), It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(flagged with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow });

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='order-attention-history-error']")));

        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='order-attention-history-entry']")));
        Assert.Empty(cut.FindAll("[data-testid='order-attention-history-error']"));
    }

    [Fact]
    public void Detail_PartialRefund_ShowsStockPicker_AndResolveSendsPicks()
    {
        var itemId = Guid.Parse("74930000-0000-0000-0000-000000000001");
        var flagged = CancelledPaidOrder() with
        {
            Status = "Paid",
            AttentionReason = "PartialRefund",
            Items =
            [
                new EcommerceOrderItemDto
                {
                    Id = itemId,
                    ProductId = Guid.NewGuid(),
                    ProductName = "Leche",
                    Quantity = 3m,
                    QuantityRestored = 0m,
                    UnitPrice = 1000m,
                    LineTotal = 3000m,
                },
            ],
        };
        SetupList(flagged);
        IReadOnlyList<PartialRefundStockRestoreLine>? captured = null;

        _orderService
            .Setup(s => s.ResolveAttentionAsync(
                flagged.Id,
                It.IsAny<string>(),
                It.IsAny<DateTimeOffset>(),
                It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Guid, string, DateTimeOffset, IReadOnlyList<PartialRefundStockRestoreLine>?, CancellationToken>(
                (_, _, _, restores, _) => captured = restores)
            .ReturnsAsync(flagged with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow });

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        // Allowed path: the banner still teaches the visible stock picker.
        cut.WaitForAssertion(() => Assert.Contains("elegí qué reponer", cut.Markup));
        Assert.NotNull(cut.Find("[data-testid='order-partial-refund-stock-picker']"));
        Assert.Contains("¿Qué mercadería te devolvieron?", cut.Find("[data-testid='order-partial-refund-stock-picker']").TextContent);
        var qty = cut.Find($"[data-testid='order-partial-refund-qty-{itemId}']");
        qty.Change("2");
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(captured));
        var pick = Assert.Single(captured!);
        Assert.Equal(itemId, pick.OrderItemId);
        Assert.Equal(2m, pick.Quantity);
    }

    [Fact]
    public void Detail_PartialRefund_ResolveWithoutPicks_SendsNullStockRestores()
    {
        var flagged = CancelledPaidOrder() with
        {
            Status = "Paid",
            AttentionReason = "PartialRefund",
            Items =
            [
                new EcommerceOrderItemDto
                {
                    Id = Guid.NewGuid(),
                    ProductId = Guid.NewGuid(),
                    ProductName = "Pan",
                    Quantity = 1m,
                    UnitPrice = 500m,
                    LineTotal = 500m,
                },
            ],
        };
        SetupList(flagged);
        IReadOnlyList<PartialRefundStockRestoreLine>? captured = new List<PartialRefundStockRestoreLine>
        {
            new() { OrderItemId = Guid.NewGuid(), Quantity = 9m },
        };
        _orderService
            .Setup(s => s.ResolveAttentionAsync(
                flagged.Id,
                It.IsAny<string>(),
                It.IsAny<DateTimeOffset>(),
                It.IsAny<IReadOnlyList<PartialRefundStockRestoreLine>?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Guid, string, DateTimeOffset, IReadOnlyList<PartialRefundStockRestoreLine>?, CancellationToken>(
                (_, _, _, restores, _) => captured = restores)
            .ReturnsAsync(flagged with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow });

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Null(captured));
    }

    [Fact]
    public void Detail_NonPartialRefund_HidesStockPicker()
    {
        SetupList(CancelledPaidOrder());

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        Assert.Empty(cut.FindAll("[data-testid='order-partial-refund-stock-picker']"));
    }

}
