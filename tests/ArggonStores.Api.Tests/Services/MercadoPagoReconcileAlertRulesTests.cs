using ArggonStores.Application.Orders;

namespace ArggonStores.Tests.Services;

public sealed class MercadoPagoReconcileAlertRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ProcessStartedAt = Now.AddHours(-1);
    private static readonly ReconcileAlert[] None = [];

    [Theory]
    [InlineData(15, 30)]
    [InlineData(7, 14)]
    [InlineData(1, 2)]
    [InlineData(0, 2)]
    [InlineData(-5, 2)]
    public void Window_IsTwiceThePeriod_AndNeverLessThanTwoMinutes(int periodMinutes, int expectedWindowMinutes)
    {
        Assert.Equal(
            TimeSpan.FromMinutes(expectedWindowMinutes),
            MercadoPagoReconcileAlertRules.Window(Options(periodMinutes)));
    }

    [Theory]
    [InlineData(3, 0, 1, true)]
    [InlineData(3, 1, 1, false)]
    [InlineData(0, 0, 1, false)]
    [InlineData(3, 0, 0, false)]
    public void MadeNoProgress_NeedsCandidatesAFailureAndNoReconcile(int candidates, int reconciled, int failed, bool expected)
    {
        Assert.Equal(expected, MercadoPagoReconcileAlertRules.MadeNoProgress(candidates, reconciled, failed));
    }

    [Theory]
    [InlineData(true, 15, 0, true)]
    [InlineData(true, 15, 29, true)]
    [InlineData(true, 15, 30, false)]
    [InlineData(true, 15, 59, false)]
    [InlineData(true, 7, 13, true)]
    [InlineData(true, 7, 14, false)]
    [InlineData(false, 15, 0, false)]
    public void SweepFailure_HoldsUntilTheWindowEnds_OnlyWhileTheJobRuns(
        bool enabled, int periodMinutes, int minutesSinceTheFailure, bool expected)
    {
        var state = new MercadoPagoReconcileState(Now, Now.AddMinutes(-minutesSinceTheFailure), 0);

        var alerts = Evaluate(state, enabled, periodMinutes);

        Assert.Equal(expected ? Only(ReconcileAlert.SweepFailure) : None, alerts);
    }

    [Fact]
    public void SweepFailure_OneTickBeforeTheWindowEnds_StillHolds()
    {
        var state = new MercadoPagoReconcileState(Now, Now - Window(15) + TimeSpan.FromTicks(1), 0);

        var alerts = Evaluate(state, enabled: true, periodMinutes: 15);

        Assert.Equal(Only(ReconcileAlert.SweepFailure), alerts);
    }

    [Fact]
    public void SweepFailure_WithoutAFailure_NeverHolds()
    {
        var alerts = Evaluate(new MercadoPagoReconcileState(Now, null, 0), enabled: true, periodMinutes: 15);

        Assert.Equal(None, alerts);
    }

    [Theory]
    [InlineData(true, 15, -1, 5, false)]
    [InlineData(true, 15, -1, 30, false)]
    [InlineData(true, 15, -1, 31, true)]
    [InlineData(true, 2, -1, 5, true)]
    [InlineData(true, 15, 10, 60, false)]
    [InlineData(true, 15, 60, 10, false)]
    [InlineData(true, 15, 30, 120, false)]
    [InlineData(true, 15, 31, 120, true)]
    [InlineData(false, 15, -1, 60, false)]
    public void Heartbeat_HoldsWhenNothingEndedInsideTheWindow_OnlyWhileTheJobRuns(
        bool enabled,
        int periodMinutes,
        int minutesSinceTheLastSweep,
        int minutesSinceTheProcessStarted,
        bool expected)
    {
        DateTime? lastOkAtUtc = minutesSinceTheLastSweep < 0 ? null : Now.AddMinutes(-minutesSinceTheLastSweep);
        var state = new MercadoPagoReconcileState(lastOkAtUtc, null, 0);

        var alerts = MercadoPagoReconcileAlertRules.Evaluate(
            Options(periodMinutes, enabled),
            state,
            null,
            Now,
            Now.AddMinutes(-minutesSinceTheProcessStarted));

        Assert.Equal(expected ? Only(ReconcileAlert.Heartbeat) : None, alerts);
    }

    [Fact]
    public void Heartbeat_ProcessOlderThanTheWindowByOneTick_IsLate()
    {
        var alerts = MercadoPagoReconcileAlertRules.Evaluate(
            Options(15), new MercadoPagoReconcileState(null, null, 0), null, Now, Now - Window(15) - TimeSpan.FromTicks(1));

        Assert.Equal(Only(ReconcileAlert.Heartbeat), alerts);
    }

    [Fact]
    public void Heartbeat_SweepOlderThanTheWindowByOneTick_IsLate()
    {
        var state = new MercadoPagoReconcileState(Now - Window(15) - TimeSpan.FromTicks(1), null, 0);

        var alerts = Evaluate(state, enabled: true, periodMinutes: 15);

        Assert.Equal(Only(ReconcileAlert.Heartbeat), alerts);
    }

    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, false)]
    [InlineData(true, 3, true)]
    [InlineData(true, 5, true)]
    [InlineData(false, 3, false)]
    public void Drift_HoldsFromTheThirdSweepInARow_OnlyWhileTheJobRuns(bool enabled, int driftSweeps, bool expected)
    {
        var state = new MercadoPagoReconcileState(Now, null, driftSweeps);

        var alerts = Evaluate(state, enabled, 15);

        Assert.Equal(expected ? Only(ReconcileAlert.Drift) : None, alerts);
    }

    [Theory]
    [InlineData(true, 15, 0, true)]
    [InlineData(true, 15, 29, true)]
    [InlineData(true, 15, 30, false)]
    [InlineData(true, 15, 90, false)]
    [InlineData(true, 7, 13, true)]
    [InlineData(true, 7, 14, false)]
    [InlineData(false, 15, 0, true)]
    public void DoubleCharge_HoldsUntilTheWindowEnds_WhetherOrNotTheJobRuns(
        bool enabled, int periodMinutes, int minutesSinceTheRaise, bool expected)
    {
        var alerts = Evaluate(
            new MercadoPagoReconcileState(Now, null, 0),
            enabled,
            periodMinutes,
            Now.AddMinutes(-minutesSinceTheRaise));

        Assert.Equal(expected ? Only(ReconcileAlert.DoubleCharge) : None, alerts);
    }

    [Fact]
    public void DoubleCharge_OneTickBeforeTheWindowEnds_StillHolds()
    {
        var alerts = Evaluate(
            new MercadoPagoReconcileState(Now, null, 0),
            enabled: true,
            periodMinutes: 15,
            raisedAtUtc: Now - Window(15) + TimeSpan.FromTicks(1));

        Assert.Equal(Only(ReconcileAlert.DoubleCharge), alerts);
    }

    [Fact]
    public void Evaluate_ReturnsEveryAlertThatHolds_InTheirOrder()
    {
        var state = new MercadoPagoReconcileState(Now.AddHours(-1), Now.AddMinutes(-10), 3);

        var alerts = Evaluate(state, enabled: true, periodMinutes: 15, raisedAtUtc: Now, processStartedAtUtc: Now.AddHours(-2));

        ReconcileAlert[] expected =
        [
            ReconcileAlert.SweepFailure, ReconcileAlert.Heartbeat, ReconcileAlert.Drift, ReconcileAlert.DoubleCharge
        ];
        Assert.Equal(expected, alerts);
    }

    private static ReconcileAlert[] Only(ReconcileAlert alert) => [alert];

    private static TimeSpan Window(int periodMinutes) => MercadoPagoReconcileAlertRules.Window(Options(periodMinutes));

    private static ReconcileOptions Options(int periodMinutes, bool enabled = true) =>
        new() { Enabled = enabled, PeriodMinutes = periodMinutes };

    private static IReadOnlyList<ReconcileAlert> Evaluate(
        MercadoPagoReconcileState state,
        bool enabled,
        int periodMinutes,
        DateTime? raisedAtUtc = null,
        DateTime? processStartedAtUtc = null) =>
        MercadoPagoReconcileAlertRules.Evaluate(
            Options(periodMinutes, enabled), state, raisedAtUtc, Now, processStartedAtUtc ?? ProcessStartedAt);
}
