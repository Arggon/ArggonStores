using System.Globalization;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class CashReconciliationPageTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedOpenedAtBuenosAires = "01/08/2026 00:00";
    private const string FormattedClosedAtBuenosAires = "01/08/2026 09:00";
    private static readonly DateTime OpenedAtUtc =
        new(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ClosedAtUtc =
        new(2026, 8, 1, 12, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IQueryCacheService> _cache = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public CashReconciliationPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture));

        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<PaginatedResponse<CashShiftSummary>>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<CashShiftSummary>>(
                new PaginatedResponse<CashShiftSummary>
                {
                    Items = new List<CashShiftSummary>
                    {
                        new()
                        {
                            Id = Guid.NewGuid(),
                            CashierName = "cajero",
                            Status = "Closed",
                            ReconciliationStatus = "Pending",
                            OpenedAt = OpenedAtUtc,
                            ClosedAt = ClosedAtUtc,
                        },
                    },
                    Page = 1,
                    PageSize = 20,
                    TotalCount = 1,
                }, false, false, null, false));
        Services.AddSingleton<ICashShiftService>(new CashShiftService(new Mock<IApiClient>().Object, _cache.Object));
    }

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        var cut = Render<CashReconciliation>();

        cut.WaitForAssertion(() => Assert.Contains("cajero", cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void ListRow_RendersConvertedFormattedTimestamps_NotRawUtc()
    {
        var cut = Render<CashReconciliation>();

        cut.WaitForAssertion(() =>
            Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        Assert.Contains(FormattedClosedAtBuenosAires, cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void ListRow_FormatsWithListDateTimePattern_WithResolvedZone()
    {
        var cut = Render<CashReconciliation>();

        cut.WaitForAssertion(() => Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.ListDateTime,
                BuenosAires),
            Times.Exactly(2));
        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 12),
                DateTimeFormats.ListDateTime,
                BuenosAires),
            Times.Exactly(2));
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "01/08/2026 00:00")]
    [InlineData("UTC", "01/08/2026 03:00")]
    public void Renders_TimestampsInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = Render<CashReconciliation>();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }
}
