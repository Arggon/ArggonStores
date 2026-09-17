using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Services.Abstractions;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// bUnit tests for the shift modals migrated to the ModalSheet primitive
/// (task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog): each renders
/// ARIA dialog semantics, closes on Escape handled by the wrapper, and keeps
/// its own title/logic intact. Presentation only — the wrapper owns the
/// sheet-on-mobile / centered-dialog-on-md+ presentation.
/// </summary>
public class ShiftModalsModalSheetTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private readonly Mock<ICashShiftService> _cashShift = new();
    private readonly Mock<IShiftActionService> _shiftActions = new();

    public ShiftModalsModalSheetTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");

        Services.AddSingleton(_cashShift.Object);
        Services.AddSingleton(_shiftActions.Object);
    }

    [Fact]
    public async Task OpenShiftModal_ShowsDialogSemantics_AndClosesOnEscape()
    {
        var cut = Render<OpenShiftModal>();
        await cut.InvokeAsync(() => cut.Instance.Show());

        Assert.Contains("role=\"dialog\"", cut.Markup);
        Assert.Contains("Abrir Turno de Caja", cut.Markup);

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.DoesNotContain("role=\"dialog\"", cut.Markup);
    }

    [Theory]
    [InlineData("payin", "Ingreso a Caja")]
    [InlineData("payout", "Retiro de Caja")]
    public async Task CashMovementModal_RendersDialogWithModeTitle_AndClosesOnEscape(string mode, string title)
    {
        var cut = Render<CashMovementModal>();
        await cut.InvokeAsync(() =>
        {
            if (mode == "payin")
            {
                cut.Instance.ShowPayIn();
            }
            else
            {
                cut.Instance.ShowPayOut();
            }
        });

        Assert.Contains("role=\"dialog\"", cut.Markup);
        Assert.Contains(title, cut.Markup);

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.DoesNotContain("role=\"dialog\"", cut.Markup);
    }

    [Fact]
    public void AdjustShiftModal_ShowsDialogForShift_AndClosesOnEscape()
    {
        var cut = Render<AdjustShiftModal>(p => p.Add(x => x.Shift, new CashShiftSummary
        {
            CashierName = "cajero",
            ExpectedBalance = 100m,
            ClosingBalance = 90m,
            Difference = -10m,
        }));

        Assert.Contains("role=\"dialog\"", cut.Markup);
        Assert.Contains("Ajustar Cierre de Caja", cut.Markup);

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.DoesNotContain("role=\"dialog\"", cut.Markup);
    }

    [Fact]
    public void ShiftReportModal_RendersDialogWithSubtitle_AndEscRequestsParentClose()
    {
        var dateTimeZone = new Mock<IDateTimeZoneService>();
        dateTimeZone
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        dateTimeZone
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.TimeOnly, CultureInfo.InvariantCulture));
        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        Services.AddSingleton(authState.Object);
        Services.AddSingleton(dateTimeZone.Object);

        var closeCount = 0;
        var cut = Render<ShiftReportModal>(p => p
            .Add(x => x.Report, new CashShiftReport
            {
                Shift = new CashShiftResponse
                {
                    CashierName = "cajero",
                    Status = "Closed",
                    OpenedAt = new DateTime(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc),
                    ClosedAt = new DateTime(2026, 8, 1, 12, 0, 0, 0, DateTimeKind.Utc),
                },
                Summary = new CashShiftReportSummary(),
            })
            .Add(x => x.OnClose, () => closeCount++));

        Assert.Contains("role=\"dialog\"", cut.Markup);
        Assert.Contains("Reporte de Turno", cut.Markup);

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.Equal(1, closeCount);
    }
}
