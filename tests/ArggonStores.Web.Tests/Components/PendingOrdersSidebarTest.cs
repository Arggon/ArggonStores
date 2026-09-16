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
}
