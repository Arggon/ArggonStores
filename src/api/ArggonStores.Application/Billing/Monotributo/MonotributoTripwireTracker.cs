using System.Diagnostics.Metrics;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Billing;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// #974 daily monotributo tripwire: two independent tracks (recategorization A + regime-exit K).
/// Alert + audit only. No auto-recategorization, filing, or charge/invoice blocks.
/// </summary>
public sealed class MonotributoTripwireTracker : IMonotributoTripwireTracker
{
    public const string PlatformSweepReason = "monotributo-tripwire-sweep";
    public const string MeterName = MonotributoTripwireMeters.Name;

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> AlertCounter =
        Meter.CreateCounter<long>("billing.monotributo_tripwire.alert");
    private static readonly Counter<long> SkippedCounter =
        Meter.CreateCounter<long>("billing.monotributo_tripwire.skipped");

    private readonly BillingOptions _billing;
    private readonly IMonotributoRollingIngresoQuery _rolling;
    private readonly IMonotributoPayingMrrQuery _mrr;
    private readonly IMonotributoTripwireAuditRepository _audits;
    private readonly TimeProvider _time;
    private readonly ILogger<MonotributoTripwireTracker> _logger;

    public MonotributoTripwireTracker(
        IOptions<BillingOptions> billing,
        IMonotributoRollingIngresoQuery rolling,
        IMonotributoPayingMrrQuery mrr,
        IMonotributoTripwireAuditRepository audits,
        TimeProvider time,
        ILogger<MonotributoTripwireTracker> logger)
    {
        _billing = billing.Value;
        _rolling = rolling;
        _mrr = mrr;
        _audits = audits;
        _time = time;
        _logger = logger;
    }

    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        if (!_billing.MonotributoTripwireEnabled)
            return 0;

        if (!MonotributoIssuerCuit.TryNormalize(_billing.MonotributoIssuerCuit, out _))
        {
            // Fail-closed: never sum every issuer. Billing and startup keep running.
            _logger.LogError("monotributo tripwire skipped: issuer CUIT not configured");
            SkippedCounter.Add(
                1,
                new KeyValuePair<string, object?>("reason", "issuer_cuit_not_configured"));
            return 0;
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var evaluationArt = MonotributoArtCalendar.TodayArt(now);
        var (fromArt, toArt) = MonotributoArtCalendar.Rolling12MonthWindow(evaluationArt);

        var snapshot = await _rolling
            .GetSnapshotAsync(fromArt, toArt, cancellationToken)
            .ConfigureAwait(false);
        if (!snapshot.IssuerFound)
        {
            _logger.LogError("monotributo tripwire skipped: issuer not found");
            SkippedCounter.Add(
                1,
                new KeyValuePair<string, object?>("reason", "issuer_not_found"));
            return 0;
        }

        var written = 0;
        foreach (var cap in BuildRollingTracks())
        {
            var evaluation = MonotributoTripwireEvaluator.EvaluateMetric(
                snapshot.RollingIngresoBrutoArs, fromArt, toArt, cap);
            written += await TryRecordAsync(evaluation, evaluationArt, now, cancellationToken)
                .ConfigureAwait(false);
        }

        // Annualized pace while history < 12 months (Finance §0.2 / metric).
        if (snapshot.FirstAuthorizedCbteFchArt is { } firstArt)
        {
            var months = MonotributoRollingIngresoMath.CountMonthsOfHistory(firstArt, evaluationArt);
            if (months < 12m)
            {
                var annualized = MonotributoRollingIngresoMath.Annualize(
                    snapshot.RollingIngresoBrutoArs, months);
                foreach (var cap in BuildAnnualizedTracks())
                {
                    var evaluation = MonotributoTripwireEvaluator.EvaluateMetric(
                        annualized, fromArt, toArt, cap,
                        isAnnualized: true, monthsOfHistory: months);
                    written += await TryRecordAsync(evaluation, evaluationArt, now, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }

        if (_billing.MonotributoTripwireProjectionEnabled)
        {
            var mrr = await _mrr.SumPayingMrrArsAsync(cancellationToken).ConfigureAwait(false);
            var projected = decimal.Round(mrr * 12m, 2, MidpointRounding.AwayFromZero);
            foreach (var cap in BuildProjectionTracks())
            {
                var evaluation = MonotributoTripwireEvaluator.EvaluateMetric(
                    projected, evaluationArt, evaluationArt, cap, isProjection: true);
                written += await TryRecordAsync(evaluation, evaluationArt, now, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        if (_billing.MonotributoUnitPriceCheckEnabled)
        {
            var unit = MonotributoUnitPriceRule.Evaluate(
                MonotributoActivityKind.Services,
                unitPriceArs: 0m,
                maxUnitPriceArs: _billing.MonotributoUnitPriceMaxArs,
                checkEnabled: true);
            _logger.LogInformation(
                "Monotributo unit-price hook outcome={Outcome} (services N/A; never blocks issuance)",
                unit.Outcome);
        }

        return written;
    }

    private IEnumerable<MonotributoCapThresholds> BuildRollingTracks()
    {
        yield return new MonotributoCapThresholds(
            _billing.MonotributoCapArs,
            string.IsNullOrWhiteSpace(_billing.MonotributoCapLabel) ? MonotributoDefaults.RecategorizationCapLabel : _billing.MonotributoCapLabel.Trim(),
            MonotributoTripwireAudit.Tracks.Recategorization,
            _billing.MonotributoWatchRatio,
            _billing.MonotributoUrgentRatio);

        if (_billing.MonotributoExitCapArs > 0m)
        {
            yield return new MonotributoCapThresholds(
                _billing.MonotributoExitCapArs,
                string.IsNullOrWhiteSpace(_billing.MonotributoExitCapLabel)
                    ? MonotributoDefaults.RegimeExitCapLabel
                    : _billing.MonotributoExitCapLabel.Trim(),
                MonotributoTripwireAudit.Tracks.RegimeExit,
                _billing.MonotributoWatchRatio,
                _billing.MonotributoUrgentRatio);
        }
    }

    private IEnumerable<MonotributoCapThresholds> BuildAnnualizedTracks()
    {
        yield return new MonotributoCapThresholds(
            _billing.MonotributoCapArs,
            string.IsNullOrWhiteSpace(_billing.MonotributoCapLabel) ? MonotributoDefaults.RecategorizationCapLabel : _billing.MonotributoCapLabel.Trim(),
            MonotributoTripwireAudit.Tracks.AnnualizedRecategorization,
            _billing.MonotributoWatchRatio,
            _billing.MonotributoUrgentRatio);

        if (_billing.MonotributoExitCapArs > 0m)
        {
            yield return new MonotributoCapThresholds(
                _billing.MonotributoExitCapArs,
                string.IsNullOrWhiteSpace(_billing.MonotributoExitCapLabel)
                    ? MonotributoDefaults.RegimeExitCapLabel
                    : _billing.MonotributoExitCapLabel.Trim(),
                MonotributoTripwireAudit.Tracks.AnnualizedRegimeExit,
                _billing.MonotributoWatchRatio,
                _billing.MonotributoUrgentRatio);
        }
    }

    private IEnumerable<MonotributoCapThresholds> BuildProjectionTracks()
    {
        yield return new MonotributoCapThresholds(
            _billing.MonotributoCapArs,
            string.IsNullOrWhiteSpace(_billing.MonotributoCapLabel) ? MonotributoDefaults.RecategorizationCapLabel : _billing.MonotributoCapLabel.Trim(),
            MonotributoTripwireAudit.Tracks.ProjectionRecategorization,
            _billing.MonotributoWatchRatio,
            _billing.MonotributoUrgentRatio);

        if (_billing.MonotributoExitCapArs > 0m)
        {
            yield return new MonotributoCapThresholds(
                _billing.MonotributoExitCapArs,
                string.IsNullOrWhiteSpace(_billing.MonotributoExitCapLabel)
                    ? MonotributoDefaults.RegimeExitCapLabel
                    : _billing.MonotributoExitCapLabel.Trim(),
                MonotributoTripwireAudit.Tracks.ProjectionRegimeExit,
                _billing.MonotributoWatchRatio,
                _billing.MonotributoUrgentRatio);
        }
    }

    private async Task<int> TryRecordAsync(
        MonotributoTripwireEvaluation evaluation,
        DateOnly evaluationArt,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var levelKey = MonotributoTripwireEvaluator.ToLevelKey(evaluation.Level);
        // Finance: alert on every level / cap / label change, including a drop to none.
        // A first-ever None is not recorded (no prior state to clear).
        var latest = await _audits
            .GetLatestForTrackAsync(evaluation.Track, cancellationToken)
            .ConfigureAwait(false);
        if (evaluation.Level == MonotributoTripwireLevel.None && latest is null)
            return 0;

        if (latest is { } previous
            && string.Equals(previous.Level, levelKey, StringComparison.Ordinal)
            && string.Equals(previous.CapLabel, evaluation.CapLabel, StringComparison.Ordinal)
            && previous.CapArs == evaluation.CapArs)
            return 0;

        if (await _audits.ExistsAsync(evaluationArt, evaluation.Track, levelKey, cancellationToken)
                .ConfigureAwait(false))
            return 0;

        var audit = MonotributoTripwireAudit.Create(
            evaluationArt,
            evaluation.Track,
            levelKey,
            evaluation.CapLabel,
            evaluation.CapArs,
            evaluation.MetricValueArs,
            evaluation.Ratio,
            evaluation.WindowFromArt,
            evaluation.WindowToArt,
            nowUtc,
            isProjection: evaluation.IsProjection,
            isAnnualized: evaluation.IsAnnualized,
            monthsOfHistory: evaluation.MonthsOfHistory);

        var added = await _audits.TryAddAsync(audit, cancellationToken).ConfigureAwait(false);
        if (!added)
            return 0;

        AlertCounter.Add(
            1,
            new KeyValuePair<string, object?>("level", levelKey),
            new KeyValuePair<string, object?>("track", evaluation.Track),
            new KeyValuePair<string, object?>("projection", evaluation.IsProjection),
            new KeyValuePair<string, object?>("annualized", evaluation.IsAnnualized));

        var amountLabel = MonotributoArsFormat.Format(evaluation.MetricValueArs);
        var capLabel = MonotributoArsFormat.Format(evaluation.CapArs);
        var kind = evaluation.IsProjection
            ? "PROJECTION"
            : evaluation.IsAnnualized
                ? "ANNUALIZED"
                : "rolling";
        _logger.LogWarning(
            "Monotributo tripwire {Kind} alert level={Level} track={Track} capLabel={CapLabel} value={Value} cap={Cap} ratio={Ratio} window={From}..{To} evalArt={EvalArt} months={Months}",
            kind,
            levelKey,
            evaluation.Track,
            evaluation.CapLabel,
            amountLabel,
            capLabel,
            evaluation.Ratio,
            evaluation.WindowFromArt,
            evaluation.WindowToArt,
            evaluationArt,
            evaluation.MonthsOfHistory);

        return 1;
    }
}
