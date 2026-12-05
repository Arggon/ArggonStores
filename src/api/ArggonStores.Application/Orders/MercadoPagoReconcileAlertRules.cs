namespace ArggonStores.Application.Orders;

public static class MercadoPagoReconcileAlertRules
{
    public static TimeSpan Window(ReconcileOptions options) =>
        TimeSpan.FromMinutes(2 * Math.Max(1, options.PeriodMinutes));

    public static bool MadeNoProgress(int candidates, int reconciled, int failed) =>
        candidates > 0 && reconciled == 0 && failed > 0;

    public static IReadOnlyList<ReconcileAlert> Evaluate(
        ReconcileOptions options,
        MercadoPagoReconcileState state,
        DateTime? lastDoubleChargeRaisedAtUtc,
        DateTime nowUtc,
        DateTime processStartedAtUtc)
    {
        var window = Window(options);
        var alerts = new List<ReconcileAlert>(4);

        if (options.Enabled
            && state.LastErrorAtUtc is { } lastErrorAtUtc
            && nowUtc - lastErrorAtUtc < window)
        {
            alerts.Add(ReconcileAlert.SweepFailure);
        }

        if (options.Enabled)
        {
            var reference = state.LastOkAtUtc is { } lastOkAtUtc && lastOkAtUtc > processStartedAtUtc
                ? lastOkAtUtc
                : processStartedAtUtc;
            if (nowUtc - reference > window)
            {
                alerts.Add(ReconcileAlert.Heartbeat);
            }
        }

        if (options.Enabled && state.DriftSweeps > 2)
        {
            alerts.Add(ReconcileAlert.Drift);
        }

        if (lastDoubleChargeRaisedAtUtc is { } raisedAtUtc && nowUtc - raisedAtUtc < window)
        {
            alerts.Add(ReconcileAlert.DoubleCharge);
        }

        return alerts;
    }
}
