using System.Globalization;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class CloseShiftScreenTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedOpenedAtBuenosAires = "00:00";
    private static readonly DateTime OpenedAtUtc =
        new(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IQueryCacheService> _cache = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public CloseShiftScreenTest()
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
                    .ToString(format ?? DateTimeFormats.TimeOnly, CultureInfo.InvariantCulture));

        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<CashShiftResponse>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse
                {
                    CashierName = "cajero",
                    Status = "Open",
                    OpenedAt = OpenedAtUtc,
                    ExpectedBalance = 100m,
                },
                false, false, null, false));
        Services.AddSingleton<ICashShiftService>(new CashShiftService(new Mock<IApiClient>().Object, _cache.Object));
        Services.AddSingleton<IShiftActionService, ShiftActionService>();
    }

    private async Task<IRenderedComponent<CloseShiftScreen>> RenderAndShowAsync()
    {
        var cut = Render<CloseShiftScreen>();
        await cut.InvokeAsync(() => cut.Instance.Show());
        return cut;
    }

    [Fact]
    public async Task Show_ResolvesTargetZone_WithCurrentStoreId()
    {
        await RenderAndShowAsync();

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ShiftHeader_RendersConvertedFormattedOpenedAt_NotRawUtc()
    {
        var cut = await RenderAndShowAsync();

        cut.WaitForAssertion(() => Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public async Task Show_FormatsWithTimeOnlyPattern_WithResolvedZone()
    {
        var cut = await RenderAndShowAsync();

        cut.WaitForAssertion(() => Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.TimeOnly,
                BuenosAires),
            Times.Once);
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "00:00")]
    [InlineData("UTC", "03:00")]
    public async Task Renders_OpenedAtInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = await RenderAndShowAsync();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }
}
