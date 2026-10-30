using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Per-store operational purge episode (#1003a). Platform-owned workflow row that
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

    public void MarkExportCompleted(DateTime completedAtUtc, DateTime utcNow)
    {
        ExportCompletedAt = DateTime.SpecifyKind(completedAtUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }
}
