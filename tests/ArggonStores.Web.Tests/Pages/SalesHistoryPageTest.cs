using System.Globalization;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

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
    private readonly Guid _storeId = Guid.NewGuid();

    public SalesHistoryPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);

        Services.AddSingleton(_receiptPrintService.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);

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
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<SalesHistory>();

        cut.WaitForAssertion(() => Assert.Contains("REC-001", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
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

        Assert.Contains("Detalle de Venta", cut.Markup);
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
}
