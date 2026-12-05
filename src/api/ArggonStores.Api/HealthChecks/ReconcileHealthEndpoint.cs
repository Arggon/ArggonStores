using System.Text.Json;
using ArggonStores.Application.Orders;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.HealthChecks;

public sealed class ReconcileHealthEndpoint(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<ReconcileOptions> options,
    TimeProvider timeProvider,
    ProcessStartTime processStartTime,
    ILogger<ReconcileHealthEndpoint> logger)
{
    public async Task WriteAsync(HttpContext context)
    {
        var reconcile = options.CurrentValue;
        var periodMinutes = Math.Max(1, reconcile.PeriodMinutes);
        var state = new MercadoPagoReconcileState(null, null, 0);
        IReadOnlyList<ReconcileAlert> alerts = [];
        var verdict = reconcile.Enabled ? Verdict.Ok : Verdict.Disabled;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IMercadoPagoReconcileStateStore>();
            state = await store.ReadAsync(context.RequestAborted);
            alerts = MercadoPagoReconcileAlertRules.Evaluate(
                reconcile,
                state,
                await store.LastDoubleChargeRaisedAtAsync(context.RequestAborted),
                timeProvider.GetUtcNow().UtcDateTime,
                processStartTime.Utc);
            verdict = alerts.Count == 0 ? verdict : Verdict.Alert;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The reconcile state could not be read for the health endpoint");
            verdict = Verdict.Error;
        }

        context.Response.StatusCode = verdict is Verdict.Ok or Verdict.Disabled
            ? StatusCodes.Status200OK
            : StatusCodes.Status503ServiceUnavailable;
        context.Response.ContentType = "application/json; charset=utf-8";
        if (HttpMethods.IsHead(context.Request.Method))
        {
            return;
        }

        await context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            status = verdict.ToString().ToLowerInvariant(),
            alerts = alerts.Select(Name).ToArray(),
            periodMinutes,
            windowMinutes = 2 * periodMinutes,
            lastOkAtUtc = state.LastOkAtUtc,
            lastErrorAtUtc = state.LastErrorAtUtc,
            driftSweeps = state.DriftSweeps
        }));
    }

    private static string Name(ReconcileAlert alert) =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(alert.ToString());

    private enum Verdict
    {
        Ok,

        Disabled,

        Alert,

        Error
    }
}
