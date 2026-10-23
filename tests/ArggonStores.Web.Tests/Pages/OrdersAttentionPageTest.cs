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

    public OrdersAttentionPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _authState.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        _authState.SetupGet(a => a.IsManager).Returns(true);
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_orderService.Object);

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

        var banner = cut.Find("[data-testid='order-attention-banner']");
        Assert.Equal("alert", banner.GetAttribute("role"));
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
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(flagged with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow });

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='order-attention-banner']")));
        _orderService.Verify(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Detail_ResolveFails_ShowsVoseoError_KeepsBanner()
    {
        var flagged = CancelledPaidOrder();
        SetupList(flagged);
        _orderService
            .Setup(s => s.ResolveAttentionAsync(flagged.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("409"));

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();
        cut.Find("[data-testid='order-attention-resolve']").Click();

        cut.WaitForAssertion(() => Assert.Contains("Actualizá el pedido e intentá de nuevo.", cut.Find("[data-testid='order-attention-resolve-error']").TextContent));
        Assert.NotNull(cut.Find("[data-testid='order-attention-banner']"));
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
        Assert.Contains("Reembolsado", cut.Find("table[data-testid='orders-table-desktop'] tbody tr").TextContent);
        cut.Find("table[data-testid='orders-table-desktop'] tbody tr").Click();

        var info = cut.Find("[data-testid='order-refunded-info']");
        Assert.Contains("Reembolsado", info.TextContent);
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

    [Fact]
    public void ResolvedFlag_ShowsNoBadge()
    {
        var resolved = CancelledPaidOrder() with { NeedsAttention = false, AttentionResolvedAt = DateTimeOffset.UtcNow };
        SetupList(resolved);

        var cut = Render<Orders>();
        cut.WaitForAssertion(() => Assert.Contains("Cliente Reembolso", cut.Markup));

        Assert.Empty(cut.FindAll($"[data-testid='order-attention-badge-desktop-{resolved.Id}']"));
    }
}
