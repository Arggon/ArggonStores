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

    /// <summary>
    /// Unexpired, unconsumed authorization for this store, or null (fail-closed).
    /// </summary>
    Task<OperationalPurgeAuthorization?> FindAvailableAuthorizationAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Insert a newly minted authorization (1003b-auth). Call under RunAs(storeId).</summary>
    Task AddAuthorizationAsync(OperationalPurgeAuthorization authorization, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically consume <paramref name="authorizationId"/> for <paramref name="runId"/>
    /// under the ambient tenant (StoreId filter) plus explicit StoreId bind (Security P3).
    /// Returns false if already consumed/expired/missing/wrong store.
    /// </summary>
    Task<bool> TryConsumeAuthorizationAsync(
        Guid authorizationId,
        Guid storeId,
        Guid runId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, int>> ArchiveFiscalAsync(
        Guid storeId,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc,
        CancellationToken cancellationToken = default);

    Task<bool> VerifyArchiveCountsAsync(
        Guid storeId,
        IReadOnlyDictionary<string, int> expected,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lock store FOR UPDATE, re-check all §6.1 gates, then delete one batch.
    /// Sets lock_timeout + statement_timeout on the transaction.
    /// </summary>
    Task<DestructiveBatchResult> DeleteBatchGuardedAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lock store FOR UPDATE and re-check §6.1 gates (no delete). Used before tombstone.
    /// </summary>
    Task<string?> LockStoreAndEvaluateGatesAsync(
        Guid storeId,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    IReadOnlyList<string> DeleteOrder { get; }

    Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default);
}

/// <summary>Result of a gated delete batch.</summary>
public sealed record DestructiveBatchResult(bool GatePassed, string? GateErrorCode, int Deleted);
