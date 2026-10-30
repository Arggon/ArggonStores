using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Append-only per-step audit for the operational purge job (#1003b / design-1003 §7).
/// No personal data: StoreId + step codes + counts + actor/job id + correlation only.
/// </summary>
public sealed class OperationalPurgeStepAudit
{
    private OperationalPurgeStepAudit()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public string Step { get; private set; } = string.Empty;
    /// <summary>jsonb totals/checksums only — never row payloads.</summary>
    public string? CountsJson { get; private set; }
    public DateTime At { get; private set; }
    /// <summary>system:operational-purge or platform subject id — never email/name.</summary>
    public string ActorOrJobId { get; private set; } = string.Empty;
    public Guid CorrelationId { get; private set; }
    public bool Success { get; private set; }
    /// <summary>Stable error code only — never exception text with PII.</summary>
    public string? ErrorCode { get; private set; }
    public bool DryRun { get; private set; }

    public static OperationalPurgeStepAudit Create(
        Guid storeId,
        string step,
        string? countsJson,
        DateTime atUtc,
        string actorOrJobId,
        Guid correlationId,
        bool success,
        string? errorCode,
        bool dryRun)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (string.IsNullOrWhiteSpace(step))
            throw new DomainValidationException("Step is required.");
        if (string.IsNullOrWhiteSpace(actorOrJobId))
            throw new DomainValidationException("ActorOrJobId is required.");

        return new OperationalPurgeStepAudit
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            Step = step.Trim(),
            CountsJson = countsJson,
            At = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc),
            ActorOrJobId = actorOrJobId.Trim(),
            CorrelationId = correlationId == Guid.Empty ? Guid.NewGuid() : correlationId,
            Success = success,
            ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? null : errorCode.Trim(),
            DryRun = dryRun,
        };
    }

    public static class Steps
    {
        public const string GateCheck = "GateCheck";
        public const string SkippedAlreadyPurged = "skipped_already_purged";
        public const string SkippedDryRun = "DryRunPlan";
        public const string ArchiveCopy = "ArchiveCopy";
        public const string ArchiveVerify = "ArchiveVerify";
        public const string DeleteBatchPrefix = "DeleteBatch:";
        public const string Tombstone = "Tombstone";
        public const string Complete = "Complete";
        public const string AuthorizationConsume = "AuthorizationConsume";
    }

    public static class ErrorCodes
    {
        public const string NotEligible = "not_eligible";
        public const string ExportMissing = "export_missing";
        public const string LegalHold = "legal_hold";
        public const string NotSuspended = "not_suspended";
        public const string DestructiveDenied = "destructive_denied";
        public const string ArchiveVerifyFailed = "archive_verify_failed";
        public const string FeatureDisabled = "feature_disabled";
        public const string AuthorizationMissing = "authorization_missing";
        public const string AuthorizationConsumed = "authorization_consumed";
    }
}
