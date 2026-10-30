using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Retention;

/// <summary>
/// Tenant-scoped purge data access. Call under <c>RunAs(storeId)</c> except
/// <see cref="ListCandidateStoreIdsAsync"/> which requires allowlisted
/// <c>RunAsPlatform("operational-purge-candidate-sweep")</c>.
/// </summary>
public interface IOperationalPurgeRepository
{
    Task<IReadOnlyList<Guid>> ListCandidateStoreIdsAsync(
        DateTime nowUtc,
        int retentionDays,
        Guid? afterStoreId,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<Store?> GetStoreAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task<(SubscriptionStatus? Status, DateTime? SuspendedSince)> GetSubscriptionClockAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    Task<StoreOperationalPurgeState?> GetPurgeStateAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task AddPurgeStateAsync(StoreOperationalPurgeState state, CancellationToken cancellationToken = default);

    Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Copy fiscal keep-set into archive tables; returns table→count map.</summary>
    Task<IReadOnlyDictionary<string, int>> ArchiveFiscalAsync(
        Guid storeId,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Verify archive row counts for this store match expected.</summary>
    Task<bool> VerifyArchiveCountsAsync(
        Guid storeId,
        IReadOnlyDictionary<string, int> expected,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Delete one batch of operational rows for <paramref name="tableKey"/> with explicit StoreId.
    /// Returns rows deleted. No-op / 0 when table already empty.
    /// </summary>
    Task<int> DeleteBatchAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        CancellationToken cancellationToken = default);

    /// <summary>Ordered purge table keys (children first). Fiscal archive / evidence / Stores / Users excluded.</summary>
    IReadOnlyList<string> DeleteOrder { get; }

    /// <summary>Soft-close: deactivate store (tombstone). Never DELETE Stores.</summary>
    Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>Deactivate staff users for the store; never hard-delete Users.</summary>
    Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default);
}
