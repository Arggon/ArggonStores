using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;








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

    public string? CountsJson { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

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





    public bool IsSameEpisode(DateTime suspendedSinceUtc)
    {
        var episode = DateTime.SpecifyKind(suspendedSinceUtc, DateTimeKind.Utc);
        return SuspendedAt == episode;
    }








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
