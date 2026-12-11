using ArggonStores.Shared.Account;
using ArggonStores.Web.Pages.Account;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class AccountOrderPaymentReturnBannerTest : BunitContext
{
    private static readonly Guid OrderId = Guid.NewGuid();

    private readonly Mock<ICustomerSessionState> customerSession = new();
    private readonly Mock<ICustomerAccountClient> accountClient = new();

    public AccountOrderPaymentReturnBannerTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        customerSession.Setup(s => s.GetAntiforgeryTokenAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("csrf-token");
        customerSession.SetupGet(s => s.IsAuthenticated).Returns(true);
        customerSession.SetupGet(s => s.Customer).Returns(new CustomerDto
        {
            Id = Guid.NewGuid(),
            Email = "jane@test.com",
            FullName = "Jane Doe"
        });

        Services.AddSingleton(customerSession.Object);
        Services.AddSingleton(accountClient.Object);
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags());
    }

    [Fact]
    public void SuccessHintOnPaidOrder_ShowsApprovedBanner()
    {
        SetupOrder(Order(status: "Paid", paymentStatus: "Paid", paidAt: DateTimeOffset.Parse("2026-10-11T09:00:00Z")));
        ReturnTo("success");

        var cut = RenderDetail();
        var banner = cut.Find("[data-testid='order-payment-return-banner']");

        Assert.Equal("approved", banner.GetAttribute("data-state"));
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Contains("Pago aprobado", banner.TextContent);
        Assert.Empty(banner.QuerySelectorAll("button"));
    }

    [Fact]
    public void PendingHintOnPendingOrder_ShowsPendingBanner()
    {
        SetupOrder(Order());
        ReturnTo("pending");

        var cut = RenderDetail();
        var banner = cut.Find("[data-testid='order-payment-return-banner']");

        Assert.Equal("pending", banner.GetAttribute("data-state"));
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Contains("quedó pendiente", banner.TextContent);
    }

    [Fact]
    public void FailureHintOnFailedOrder_ShowsRejectedAlertBanner()
    {
        SetupOrder(Order(status: "Failed", paymentStatus: "Failed"));
        ReturnTo("failure");

        var cut = RenderDetail();
        var banner = cut.Find("[data-testid='order-payment-return-banner']");

        Assert.Equal("rejected", banner.GetAttribute("data-state"));
        Assert.Equal("alert", banner.GetAttribute("role"));
        Assert.Contains("no se completó", banner.TextContent);
        Assert.NotEmpty(cut.FindAll("[data-testid='order-pay-now']"));
    }

    [Fact]
    public void SuccessHintOnStillPendingOrder_ShowsConfirmingAndNeverClaimsPaid()
    {
        SetupOrder(Order());
        ReturnTo("success");

        var cut = RenderDetail();
        var banner = cut.Find("[data-testid='order-payment-return-banner']");

        Assert.Equal("confirming", banner.GetAttribute("data-state"));
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Contains("confirmando", banner.TextContent);
        Assert.DoesNotContain("aprobado", banner.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pagado", banner.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Pendiente de pago", cut.Find("[data-testid='order-detail-status']").TextContent.Trim());
    }

    [Fact]
    public void SuccessHintOnPaymentInReview_ShowsConfirming()
    {
        SetupOrder(Order(paymentInReview: true));
        ReturnTo("success");

        var cut = RenderDetail();
        var banner = cut.Find("[data-testid='order-payment-return-banner']");

        Assert.Equal("confirming", banner.GetAttribute("data-state"));
        Assert.DoesNotContain("aprobado", banner.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SettledPaidOrderWithoutHint_ShowsPaidStateAndNoBanner()
    {
        SetupOrder(Order(status: "Paid", paymentStatus: "Paid", paidAt: DateTimeOffset.Parse("2026-10-11T09:00:00Z")));

        var cut = RenderDetail();

        Assert.Empty(cut.FindAll("[data-testid='order-payment-return-banner']"));
        Assert.Equal("Pagada", cut.Find("[data-testid='order-detail-status']").TextContent.Trim());
        Assert.Contains("Pagado el", cut.Markup);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("approved")]
    [InlineData("whatever")]
    public void UnrecognizedOrAbsentHint_ShowsNoBanner(string? hint)
    {
        SetupOrder(Order());
        if (hint is not null)
        {
            ReturnTo(hint);
        }

        var cut = RenderDetail();

        Assert.Empty(cut.FindAll("[data-testid='order-payment-return-banner']"));
    }

    [Fact]
    public void ReturnHint_IsNotSentToTheApiAndIsStrippedFromTheUrl()
    {
        SetupOrder(Order());
        ReturnTo("success");

        _ = RenderDetail();

        accountClient.Verify(
            c => c.GetOrderDetailAsync(OrderId, It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.DoesNotContain("paymentStatus", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("Fulfilled")]
    public void WithdrawalEnabled_PaidOrFulfilledOrder_ShowsTheArrepentimientoEntry(string status)
    {
        SetupOrder(Order(status: status, paymentStatus: "Paid", paidAt: DateTimeOffset.Parse("2026-10-11T09:00:00Z")));

        var cut = RenderDetail();

        var link = cut.Find("[data-testid='order-detail-withdrawal-link']");
        Assert.Contains(
            $"/arrepentimiento?orderId={OrderId}&email=jane%40test.com",
            link.GetAttribute("href"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void WithdrawalEnabled_PendingOrder_HidesTheArrepentimientoEntry()
    {
        SetupOrder(Order());

        var cut = RenderDetail();

        Assert.Empty(cut.FindAll("[data-testid='order-detail-withdrawal-link']"));
    }

    [Fact]
    public void WithdrawalDisabled_PaidOrder_HidesTheArrepentimientoEntry()
    {
        Services.AddSingleton<IFeatureFlags>(new TestFeatureFlags(withdrawalRequestsEnabled: false));
        SetupOrder(Order(status: "Paid", paymentStatus: "Paid", paidAt: DateTimeOffset.Parse("2026-10-11T09:00:00Z")));

        var cut = RenderDetail();

        Assert.Empty(cut.FindAll("[data-testid='order-detail-withdrawal-link']"));
    }

    private static CustomerOrderDetailDto Order(
        string status = "PendingPayment",
        string paymentStatus = "Pending",
        bool paymentInReview = false,
        DateTimeOffset? paidAt = null) => new()
        {
            Id = OrderId,
            StoreId = Guid.NewGuid(),
            StoreName = "Mi Tienda",
            StoreSubdomain = "mi-tienda",
            Status = status,
            PaymentStatus = paymentStatus,
            PaymentMethod = "Card",
            FulfillmentMethod = "Pickup",
            PaymentInReview = paymentInReview,
            SubTotal = 22m,
            TaxTotal = 3.5m,
            Total = 25.5m,
            CreatedAt = DateTimeOffset.Parse("2026-10-10T12:00:00Z"),
            PaidAt = paidAt,
            Items =
            [
                new EcommerceOrderItemDto
                {
                    ProductName = "Manzanas",
                    Barcode = "777",
                    UnitPrice = 25.5m,
                    Quantity = 1m,
                    LineSubTotal = 22m,
                    LineTaxTotal = 3.5m,
                    LineTotal = 25.5m
                }
            ]
        };

    private void SetupOrder(CustomerOrderDetailDto detail) =>
        accountClient
            .Setup(c => c.GetOrderDetailAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(detail);

    private void ReturnTo(string hint) =>
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/account/orders/{OrderId}?paymentStatus={hint}", forceLoad: false);

    private IRenderedComponent<MyOrderDetail> RenderDetail()
    {
        var cut = Render<MyOrderDetail>(p => p.Add(x => x.OrderId, OrderId));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='order-detail-status']")));
        return cut;
    }
}
