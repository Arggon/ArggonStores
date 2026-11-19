using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Per-store operational purge episode (#1003a/#1003b). Platform-owned workflow row that
/// carries <see cref="StoreId"/> and is <see cref="ITenantScoped"/> so 1003b work
/// under <c>RunAs(storeId)</c> sees only that store's state (ADR-0008). Candidate
/// creation from a platform sweep must <c>RunAs(storeId)</c> before insert/update.
/// Legal hold that blocks purge lives on <see cref="Store"/> (SoT), not here.
/// </summary>
public sealed class StoreOperationalPurgeState : ITenantScoped
{
    private StoreOperationalPurgeState()
    {
    }

    public Guid StoreId { get; private set; }
    public DateTime SuspendedAt { get; private set; }
    public DateTime PurgeEligibleAt { get; private set; }
    public DateTime? ExportCompletedAt { get; private set; }
    public OperationalPurgeStatus Status { get; private set; }
    public string? LastCompletedStep { get; private set; }
    /// <summary>jsonb map of table → counts/checksums at last successful step.</summary>
    public string? CountsJson { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    /// <summary>Authorization row consumed for this episode (Security P2-1 resume).</summary>
    public Guid? ConsumedAuthorizationId { get; private set; }

    public static StoreOperationalPurgeState CreatePending(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        DateTime utcNow)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (purgeEligibleAtUtc < suspendedAtUtc)
            throw new DomainValidationException("PurgeEligibleAt must be on or after SuspendedAt.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new StoreOperationalPurgeState
        {
            StoreId = storeId,
            SuspendedAt = DateTime.SpecifyKind(suspendedAtUtc, DateTimeKind.Utc),
            PurgeEligibleAt = DateTime.SpecifyKind(purgeEligibleAtUtc, DateTimeKind.Utc),
            Status = OperationalPurgeStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void RecordAuthorizationConsumed(Guid authorizationId, DateTime utcNow)
    {
        if (authorizationId == Guid.Empty)
            throw new DomainValidationException("AuthorizationId is required.");
        ConsumedAuthorizationId = authorizationId;
        Touch(utcNow);
    }

    /// <summary>
    /// True when <paramref name="suspendedSinceUtc"/> matches this row's episode
    /// (<see cref="SuspendedAt"/>). Used to fail closed across reactivation.
    /// </summary>
    public bool IsSameEpisode(DateTime suspendedSinceUtc)
    {
        var episode = DateTime.SpecifyKind(suspendedSinceUtc, DateTimeKind.Utc);
        return SuspendedAt == episode;
    }

    /// <summary>
    /// Re-arms the row for a new suspension episode (reactivate → resuspend).
    /// Clears <see cref="ExportCompletedAt"/> so a prior-episode export cannot unlock purge.
    /// Does not apply to an already-<see cref="OperationalPurgeStatus.Purged"/> row.
    /// Persistence after #1143 is DEFINER-only (<c>purge_state_mark_export_completed</c> /
    /// <c>purge_state_transition</c>); an EF <c>SaveChanges</c> must not write episode/export columns.
    /// </summary>
    public void RearmForNewEpisode(DateTime suspendedAtUtc, DateTime purgeEligibleAtUtc, DateTime utcNow)
    {
        if (Status == OperationalPurgeStatus.Purged)
            throw new DomainValidationException("Cannot re-arm a purged episode.");
        if (purgeEligibleAtUtc < suspendedAtUtc)
            throw new DomainValidationException("PurgeEligibleAt must be on or after SuspendedAt.");

        SuspendedAt = DateTime.SpecifyKind(suspendedAtUtc, DateTimeKind.Utc);
        PurgeEligibleAt = DateTime.SpecifyKind(purgeEligibleAtUtc, DateTimeKind.Utc);
        ExportCompletedAt = null;
        ConsumedAuthorizationId = null;
        Status = OperationalPurgeStatus.Pending;
        LastCompletedStep = null;
        CountsJson = null;
        Touch(utcNow);
    }

    /// <summary>
    /// Records the first successful merchant export for this episode (Legal Q7 / #1023).
    /// Idempotent: later calls keep the original <see cref="ExportCompletedAt"/>.
    /// Persistence after #1143 is DEFINER-only (<c>purge_state_mark_export_completed</c>);
    /// EF must not emit <see cref="ExportCompletedAt"/> on update (<c>AfterSaveBehavior.Ignore</c>).
    /// </summary>
    public void MarkExportCompleted(DateTime completedAtUtc, DateTime utcNow)
    {
        if (ExportCompletedAt is not null)
            return;

        ExportCompletedAt = DateTime.SpecifyKind(completedAtUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public void BeginArchiving(DateTime utcNow)
    {
        EnsureNotTerminal();
        if (Status is not (OperationalPurgeStatus.Pending or OperationalPurgeStatus.Archiving or OperationalPurgeStatus.Failed))
            throw new DomainValidationException($"Cannot begin archiving from {Status}.");
        Status = OperationalPurgeStatus.Archiving;
        Touch(utcNow);
    }

    public void MarkArchived(string lastStep, string? countsJson, DateTime utcNow)
    {
        if (Status is not (OperationalPurgeStatus.Archiving or OperationalPurgeStatus.Archived))
            throw new DomainValidationException($"Cannot mark archived from {Status}.");
        Status = OperationalPurgeStatus.Archived;
        Checkpoint(lastStep, countsJson, utcNow);
    }

    public void BeginPurging(DateTime utcNow)
    {
        if (Status is not (OperationalPurgeStatus.Archived or OperationalPurgeStatus.Purging))
            throw new DomainValidationException($"Cannot begin purging from {Status}.");
        Status = OperationalPurgeStatus.Purging;
        Touch(utcNow);
    }

    public void MarkPurged(string lastStep, string? countsJson, DateTime utcNow)
    {
        if (Status is not (OperationalPurgeStatus.Purging or OperationalPurgeStatus.Purged))
            throw new DomainValidationException($"Cannot mark purged from {Status}.");
        Status = OperationalPurgeStatus.Purged;
        Checkpoint(lastStep, countsJson, utcNow);
    }

    public void MarkFailed(string step, string? countsJson, DateTime utcNow)
    {
        if (Status == OperationalPurgeStatus.Purged)
            throw new DomainValidationException("Cannot fail a purged episode.");
        Status = OperationalPurgeStatus.Failed;
        Checkpoint(step, countsJson, utcNow);
    }

    public void Checkpoint(string lastStep, string? countsJson, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(lastStep))
            throw new DomainValidationException("LastCompletedStep is required.");
        LastCompletedStep = lastStep.Trim();
        if (countsJson is not null)
            CountsJson = countsJson;
        Touch(utcNow);
    }

    public bool IsAlreadyPurged => Status == OperationalPurgeStatus.Purged;

    private void EnsureNotTerminal()
    {
        if (Status == OperationalPurgeStatus.Purged)
            throw new DomainValidationException("Episode already purged.");
    }

    private void Touch(DateTime utcNow) =>
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
}
