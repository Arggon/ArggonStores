using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// #974 monotributo tripwire — append-only alert audit (one row per ART day / track / level).
/// Alert-only: never mutates tax status, category, charges, or invoices.
/// </summary>
public sealed class MonotributoTripwireAudit
{
    private MonotributoTripwireAudit()
    {
    }

    public Guid Id { get; private set; }
    /// <summary>ART calendar date of the evaluation (idempotency key part).</summary>
    public DateOnly EvaluationDateArt { get; private set; }
    /// <summary>
    /// Track key: <c>recategorization</c> / <c>regime-exit</c> /
    /// <c>annualized-recategorization</c> / <c>annualized-regime-exit</c> /
    /// <c>projection-recategorization</c> / <c>projection-regime-exit</c>.
    /// </summary>
    public string Track { get; private set; } = string.Empty;
    /// <summary><c>none</c> / <c>watch</c> / <c>urgent</c> / <c>breach</c>. <c>none</c> records a clear so a later re-cross can alert.</summary>
    public string Level { get; private set; } = string.Empty;
    public string CapLabel { get; private set; } = string.Empty;
    public decimal CapArs { get; private set; }
    /// <summary>Metric value that tripped (rolling, annualized, or projected MRR×12).</summary>
    public decimal MetricValueArs { get; private set; }
    public decimal Ratio { get; private set; }
    public DateOnly WindowFromArt { get; private set; }
    public DateOnly WindowToArt { get; private set; }
    public bool IsProjection { get; private set; }
    public bool IsAnnualized { get; private set; }
    public decimal? MonthsOfHistory { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static class Tracks
    {
        public const string Recategorization = "recategorization";
        public const string RegimeExit = "regime-exit";
        public const string AnnualizedRecategorization = "annualized-recategorization";
        public const string AnnualizedRegimeExit = "annualized-regime-exit";
        public const string ProjectionRecategorization = "projection-recategorization";
        public const string ProjectionRegimeExit = "projection-regime-exit";
    }

    public static class Levels
    {
        public const string None = "none";
        public const string Watch = "watch";
        public const string Urgent = "urgent";
        public const string Breach = "breach";
    }

    public static MonotributoTripwireAudit Create(
        DateOnly evaluationDateArt,
        string track,
        string level,
        string capLabel,
        decimal capArs,
        decimal metricValueArs,
        decimal ratio,
        DateOnly windowFromArt,
        DateOnly windowToArt,
        DateTime createdAtUtc,
        bool isProjection = false,
        bool isAnnualized = false,
        decimal? monthsOfHistory = null,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(track))
            throw new DomainValidationException("Track is required.");
        if (string.IsNullOrWhiteSpace(level))
            throw new DomainValidationException("Level is required.");
        if (string.IsNullOrWhiteSpace(capLabel))
            throw new DomainValidationException("CapLabel is required.");
        if (capArs <= 0m)
            throw new DomainValidationException("CapArs must be greater than zero.");
        if (metricValueArs < 0m)
            throw new DomainValidationException("MetricValueArs cannot be negative.");
        if (ratio < 0m)
            throw new DomainValidationException("Ratio cannot be negative.");
        if (windowFromArt > windowToArt)
            throw new DomainValidationException("WindowFromArt cannot be after WindowToArt.");
        if (monthsOfHistory is { } m && m < 1m)
            throw new DomainValidationException("MonthsOfHistory must be ≥ 1 when set.");

        return new MonotributoTripwireAudit
        {
            Id = id ?? Guid.NewGuid(),
            EvaluationDateArt = evaluationDateArt,
            Track = track.Trim(),
            Level = level.Trim(),
            CapLabel = capLabel.Trim(),
            CapArs = decimal.Round(capArs, 2, MidpointRounding.AwayFromZero),
            MetricValueArs = decimal.Round(metricValueArs, 2, MidpointRounding.AwayFromZero),
            Ratio = decimal.Round(ratio, 6, MidpointRounding.AwayFromZero),
            WindowFromArt = windowFromArt,
            WindowToArt = windowToArt,
            IsProjection = isProjection,
            IsAnnualized = isAnnualized,
            MonthsOfHistory = monthsOfHistory is { } mh
                ? decimal.Round(mh, 6, MidpointRounding.AwayFromZero)
                : null,
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc),
        };
    }
}
