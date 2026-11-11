using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Global seller plan (B0–B4). Seeded by migration; app role is SELECT-only (Data N4).
/// Volume match: <c>VolumeMinArs &lt;= V</c> and (<c>VolumeMaxArs</c> is null or <c>V &lt; VolumeMaxArs</c>).
/// </summary>
public sealed class SubscriptionPlan
{
    private SubscriptionPlan()
    {
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public SubscriptionCadence Cadence { get; private set; }
    public decimal AmountArs { get; private set; }
    public string Currency { get; private set; } = "ARS";
    public string? LimitsJson { get; private set; }
    public decimal VolumeMinArs { get; private set; }
    public decimal? VolumeMaxArs { get; private set; }
    public string? MpPreapprovalPlanId { get; private set; }
    public bool IsPublished { get; private set; }
    public bool IsSelfServe { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>Deterministic seed ids used by the Slice 1 migration.</summary>
    public static class SeedIds
    {
        public static readonly Guid B0 = Guid.Parse("a9730000-0000-4000-8000-0000000000b0");
        public static readonly Guid B1 = Guid.Parse("a9730000-0000-4000-8000-0000000000b1");
        public static readonly Guid B2 = Guid.Parse("a9730000-0000-4000-8000-0000000000b2");
        public static readonly Guid B3 = Guid.Parse("a9730000-0000-4000-8000-0000000000b3");
        public static readonly Guid B4 = Guid.Parse("a9730000-0000-4000-8000-0000000000b4");
    }

    public static SubscriptionPlan Create(
        Guid id,
        string code,
        string displayName,
        decimal amountArs,
        decimal volumeMinArs,
        decimal? volumeMaxArs,
        bool isSelfServe,
        DateTime utcNow,
        bool isPublished = true)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainValidationException("Plan code is required.");
        if (string.IsNullOrWhiteSpace(displayName))
            throw new DomainValidationException("Plan display name is required.");
        if (amountArs < 0)
            throw new DomainValidationException("Plan amount cannot be negative.");
        if (volumeMinArs < 0)
            throw new DomainValidationException("VolumeMinArs cannot be negative.");
        if (volumeMaxArs is { } max && max <= volumeMinArs)
            throw new DomainValidationException("VolumeMaxArs must be greater than VolumeMinArs.");

        return new SubscriptionPlan
        {
            Id = id,
            Code = code.Trim(),
            DisplayName = displayName.Trim(),
            Cadence = SubscriptionCadence.Monthly,
            AmountArs = amountArs,
            Currency = "ARS",
            VolumeMinArs = volumeMinArs,
            VolumeMaxArs = volumeMaxArs,
            IsPublished = isPublished,
            IsSelfServe = isSelfServe,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };
    }

    public bool MatchesVolume(decimal volumeArs) =>
        volumeArs >= VolumeMinArs && (VolumeMaxArs is null || volumeArs < VolumeMaxArs.Value);

    /// <summary>
    /// Published plans must form a contiguous non-overlapping half-open cover starting at 0.
    /// </summary>
    public static void AssertPublishedContiguousNonOverlapping(IReadOnlyList<SubscriptionPlan> published)
    {
        var ordered = published
            .Where(p => p.IsPublished)
            .OrderBy(p => p.VolumeMinArs)
            .ToList();
        if (ordered.Count == 0)
            throw new DomainValidationException("At least one published plan is required.");
        if (ordered[0].VolumeMinArs != 0m)
            throw new DomainValidationException("Lowest published plan must start at VolumeMinArs = 0.");

        for (var i = 0; i < ordered.Count; i++)
        {
            var plan = ordered[i];
            if (i < ordered.Count - 1)
            {
                if (plan.VolumeMaxArs is null)
                    throw new DomainValidationException($"Plan {plan.Code} is not the top band but has open VolumeMaxArs.");
                if (ordered[i + 1].VolumeMinArs != plan.VolumeMaxArs.Value)
                    throw new DomainValidationException(
                        $"Gap or overlap between {plan.Code} and {ordered[i + 1].Code}: " +
                        $"expected next Min = {plan.VolumeMaxArs}, got {ordered[i + 1].VolumeMinArs}.");
            }
            else if (plan.VolumeMaxArs is not null)
            {
                throw new DomainValidationException($"Top published plan {plan.Code} must have open VolumeMaxArs (null).");
            }
        }
    }
}
