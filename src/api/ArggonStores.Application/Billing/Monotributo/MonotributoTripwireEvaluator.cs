using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Monotributo;

public enum MonotributoTripwireLevel
{
    None = 0,
    Watch = 1,
    Urgent = 2,
    Breach = 3,
}

public readonly record struct MonotributoCapThresholds(
    decimal CapArs,
    string CapLabel,
    string Track,
    decimal WatchRatio,
    decimal UrgentRatio);

public readonly record struct MonotributoTripwireEvaluation(
    MonotributoTripwireLevel Level,
    decimal CapArs,
    string CapLabel,
    string Track,
    decimal MetricValueArs,
    decimal Ratio,
    DateOnly WindowFromArt,
    DateOnly WindowToArt,
    bool IsProjection,
    bool IsAnnualized,
    decimal? MonthsOfHistory);

/// <summary>
/// Pure threshold math for the #974 monotributo tripwire (two independent tracks: A + K).
/// </summary>
public static class MonotributoTripwireEvaluator
{
    public const decimal DefaultWatchRatio = MonotributoDefaults.WatchRatio;
    public const decimal DefaultUrgentRatio = MonotributoDefaults.UrgentRatio;

    /// <summary>Default recategorization-track cap (categoría A tope, ARCA desde 1/08/2026).</summary>
    public const decimal DefaultRecategorizationCapArs = MonotributoDefaults.RecategorizationCapArs;

    /// <summary>Default regime-exit-track cap (categoría K tope, ARCA desde 1/08/2026).</summary>
    public const decimal DefaultRegimeExitCapArs = MonotributoDefaults.RegimeExitCapArs;

    public static MonotributoTripwireLevel Classify(
        decimal metricValueArs,
        decimal capArs,
        decimal watchRatio = DefaultWatchRatio,
        decimal urgentRatio = DefaultUrgentRatio)
    {
        if (capArs <= 0m)
            throw new ArgumentOutOfRangeException(nameof(capArs), capArs, "Cap must be greater than zero.");
        if (watchRatio <= 0m || watchRatio >= 1m)
            throw new ArgumentOutOfRangeException(nameof(watchRatio));
        if (urgentRatio <= watchRatio || urgentRatio >= 1m)
            throw new ArgumentOutOfRangeException(nameof(urgentRatio));

        var value = decimal.Round(metricValueArs, 2, MidpointRounding.AwayFromZero);
        var cap = decimal.Round(capArs, 2, MidpointRounding.AwayFromZero);

        if (value > cap)
            return MonotributoTripwireLevel.Breach;

        var urgentFloor = decimal.Round(cap * urgentRatio, 2, MidpointRounding.AwayFromZero);
        var watchFloor = decimal.Round(cap * watchRatio, 2, MidpointRounding.AwayFromZero);
        if (value >= urgentFloor)
            return MonotributoTripwireLevel.Urgent;
        if (value >= watchFloor)
            return MonotributoTripwireLevel.Watch;
        return MonotributoTripwireLevel.None;
    }

    public static MonotributoTripwireEvaluation EvaluateMetric(
        decimal metricValueArs,
        DateOnly windowFromArt,
        DateOnly windowToArt,
        MonotributoCapThresholds cap,
        bool isProjection = false,
        bool isAnnualized = false,
        decimal? monthsOfHistory = null)
    {
        var level = Classify(metricValueArs, cap.CapArs, cap.WatchRatio, cap.UrgentRatio);
        var value = decimal.Round(metricValueArs, 2, MidpointRounding.AwayFromZero);
        var capArs = decimal.Round(cap.CapArs, 2, MidpointRounding.AwayFromZero);
        var ratio = capArs == 0m ? 0m : decimal.Round(value / capArs, 6, MidpointRounding.AwayFromZero);

        // Projection is soft FYI at watch-or-above — never escalate projection to urgent/breach alone.
        if (isProjection && level != MonotributoTripwireLevel.None)
            level = MonotributoTripwireLevel.Watch;

        return new MonotributoTripwireEvaluation(
            level,
            capArs,
            cap.CapLabel,
            cap.Track,
            value,
            ratio,
            windowFromArt,
            windowToArt,
            isProjection,
            isAnnualized,
            monthsOfHistory);
    }

    public static string ToLevelKey(MonotributoTripwireLevel level) => level switch
    {
        MonotributoTripwireLevel.None => MonotributoTripwireAudit.Levels.None,
        MonotributoTripwireLevel.Watch => MonotributoTripwireAudit.Levels.Watch,
        MonotributoTripwireLevel.Urgent => MonotributoTripwireAudit.Levels.Urgent,
        MonotributoTripwireLevel.Breach => MonotributoTripwireAudit.Levels.Breach,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown tripwire level."),
    };
}
