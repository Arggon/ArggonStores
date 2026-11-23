using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;





public sealed class MonotributoTripwireAudit
{
    private MonotributoTripwireAudit()
    {
    }

    public Guid Id { get; private set; }

    public DateOnly EvaluationDateArt { get; private set; }





    public string Track { get; private set; } = string.Empty;

    public string Level { get; private set; } = string.Empty;
    public string CapLabel { get; private set; } = string.Empty;
    public decimal CapArs { get; private set; }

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
