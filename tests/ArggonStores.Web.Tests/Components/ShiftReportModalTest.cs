using ArggonStores.Shared.CashShift;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class ShiftReportModalTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedDateBuenosAires = "01/08/2026";
    private const string FormattedOpenedAtBuenosAires = "00:00";
    private const string FormattedClosedAtBuenosAires = "09:00";
    private static readonly DateTime OpenedAtUtc =
        new(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ClosedAtUtc =
        new(2026, 8, 1, 12, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public ShiftReportModalTest()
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
    }

    private CashShiftReport CreateReport(bool withClosedAt = true) => new()
    {
        Shift = new ArggonStores.Shared.CashShift.CashShiftResponse
        {
            CashierName = "cajero",
            Status = "Closed",
            OpenedAt = OpenedAtUtc,
            ClosedAt = withClosedAt ? ClosedAtUtc : null,
        },
        Summary = new CashShiftReportSummary(),
        Transactions = [],
    };

    [Fact]
    public void ResolvesTargetZone_WithCurrentStoreId()
    {
        Render<ShiftReportModal>(parameters => parameters
            .Add(p => p.Report, CreateReport())
            .Add(p => p.OnClose, () => { }));

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void Header_RendersConvertedFormattedDateAndTimes_NotRawUtc()
    {
        var cut = Render<ShiftReportModal>(parameters => parameters
            .Add(p => p.Report, CreateReport())
            .Add(p => p.OnClose, () => { }));

        Assert.Contains(FormattedDateBuenosAires, cut.Markup);
        Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup);
        Assert.Contains(FormattedClosedAtBuenosAires, cut.Markup);
        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public void Formats_WithDateOnlyAndTimeOnlyPatterns()
    {
        Render<ShiftReportModal>(parameters => parameters
            .Add(p => p.Report, CreateReport())
            .Add(p => p.OnClose, () => { }));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.DateOnly,
                BuenosAires),
            Times.Once);
        _dateTimeZoneService.Verify(
            s => s.Format(
                It.IsAny<DateTimeOffset>(),
                DateTimeFormats.TimeOnly,
                BuenosAires),
            Times.Exactly(2));
    }

    [Fact]
    public void OpenShift_ShowsEnCurso_WhenClosedAtMissing()
    {
        var cut = Render<ShiftReportModal>(parameters => parameters
            .Add(p => p.Report, CreateReport(withClosedAt: false))
            .Add(p => p.OnClose, () => { }));

        Assert.Contains("En curso", cut.Markup);
        Assert.DoesNotContain(FormattedClosedAtBuenosAires, cut.Markup);
    }

    [Fact]
    public void Amounts_RenderInArgentineMoneyFormat()
    {
        var report = CreateReport();
        report.Shift.OpeningBalance = 20000m;
        var cut = Render<ShiftReportModal>(parameters => parameters
            .Add(p => p.Report, report)
            .Add(p => p.OnClose, () => { }));

        Assert.Contains("$20.000,00", cut.Markup);
        Assert.DoesNotContain("20,000.00", cut.Markup);
    }
}
