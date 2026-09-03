using ArggonStores.Shared.CashShift;
using ArggonStores.Web.Components;
using ArggonStores.Web.Services.Abstractions;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// bUnit tests for <see cref="CheckoutShiftStatus"/> (task 4.3): the component
/// self-injects IDateTimeZoneService and renders the open-shift header,
/// the opened-at time converted/formatted to the store display zone, and the
/// shift action callbacks.
/// </summary>
public class CheckoutShiftStatusTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private static readonly DateTime OpenedAtUtc = new(2026, 8, 1, 3, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZone = new();
    private readonly Guid _storeId = Guid.NewGuid();

    public CheckoutShiftStatusTest()
    {
        _authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_dateTimeZone.Object);

        _dateTimeZone
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZone
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.TimeOnly, CultureInfo.InvariantCulture));
    }

    private static CashShiftResponse OpenShift() => new()
    {
        OpenedAt = OpenedAtUtc,
        Status = "Open",
        ExpectedBalance = 1500.5m
    };

    [Fact]
    public void OpenShift_RendersHeaderAndConvertedOpenedAt()
    {
        var cut = Render<CheckoutShiftStatus>(p => p
            .Add(c => c.Shift, OpenShift())
            .Add(c => c.IsLoading, false));

        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));
        // 03:00 UTC → 00:00 in Buenos Aires (same as the page rendered before extraction).
        Assert.Contains("00:00", cut.Markup);
        Assert.DoesNotContain("03:00", cut.Markup);
        Assert.Contains("Esperado: $1,500.50", cut.Markup);

        _dateTimeZone.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void Loading_RendersSpinnerWithoutShiftActions()
    {
        var cut = Render<CheckoutShiftStatus>(p => p
            .Add(c => c.Shift, null)
            .Add(c => c.IsLoading, true));

        Assert.DoesNotContain("Turno Abierto", cut.Markup);
        Assert.DoesNotContain("Sin turno abierto", cut.Markup);
        Assert.Contains("progress_activity", cut.Markup);
    }

    [Fact]
    public void NoShift_RendersClosedState()
    {
        var cut = Render<CheckoutShiftStatus>(p => p
            .Add(c => c.Shift, null)
            .Add(c => c.IsLoading, false));

        Assert.Contains("Sin turno abierto", cut.Markup);
        Assert.Contains("Abrir Caja", cut.Markup);
    }

    [Fact]
    public async Task ShiftActions_RaiseCallbacks()
    {
        var open = 0;
        var close = 0;
        var payIn = 0;
        var payOut = 0;
        var cut = Render<CheckoutShiftStatus>(p => p
            .Add(c => c.Shift, OpenShift())
            .Add(c => c.IsLoading, false)
            .Add(c => c.OnOpenShift, () => open++)
            .Add(c => c.OnCloseShift, () => close++)
            .Add(c => c.OnPayIn, () => payIn++)
            .Add(c => c.OnPayOut, () => payOut++));

        cut.WaitForAssertion(() => Assert.Contains("Turno Abierto", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Ingreso")).Click();
        cut.FindAll("button").First(b => b.TextContent.Contains("Retiro")).Click();
        cut.FindAll("button").First(b => b.TextContent.Contains("Corte de Caja")).Click();

        Assert.Equal(1, payIn);
        Assert.Equal(1, payOut);
        Assert.Equal(1, close);
        Assert.Equal(0, open);

        // Closed state: Abrir Caja raises OnOpenShift.
        var closed = Render<CheckoutShiftStatus>(p => p
            .Add(c => c.Shift, null)
            .Add(c => c.IsLoading, false)
            .Add(c => c.OnOpenShift, () => open++));
        closed.FindAll("button").First(b => b.TextContent.Contains("Abrir Caja")).Click();

        Assert.Equal(1, open);
    }
}
