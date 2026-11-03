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

    /// <summary>
    /// Create a Pending purge-state row via <c>purge_state_ensure_pending</c> (SECURITY DEFINER)
    /// when missing. Does not rebind an existing episode. Call under <c>RunAs(storeId)</c>.
    /// </summary>
    Task EnsurePendingAsync(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Apply a processor status/checkpoint/auth transition via <c>purge_state_transition</c>
    /// (SECURITY DEFINER). Call under <c>RunAs(storeId)</c>.
    /// </summary>
    Task ApplyTransitionAsync(
        Guid storeId,
        string action,
        string? lastStep,
        string? countsJson,
        Guid? authorizationId,
        CancellationToken cancellationToken = default);

    Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Unexpired, unconsumed authorization for this store, or null (fail-closed).
    /// </summary>
    Task<OperationalPurgeAuthorization?> FindAvailableAuthorizationAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Mint via migrator-owned <c>purge_authorization_mint</c> (SECURITY DEFINER). Call under
    /// <c>RunAs(storeId)</c>. Sets ApprovedAt/ExpiresAt and writes PlatformAudits in the same call.
    /// </summary>
    Task<OperationalPurgeAuthorizationMintResult> MintAuthorizationAsync(
        Guid storeId,
        string reason,
        string actorOid,
        string actorTid,
        long? authTime,
        string? amrSummary,
        string? acrsSummary,
        Guid correlationId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Mark ExportCompletedAt via migrator-owned <c>purge_state_mark_export_completed</c>
    /// (SECURITY DEFINER). Call under <c>RunAs(storeId)</c>. Creates/re-arms the purge-state
    /// row for the current suspension episode, sets ExportCompletedAt once (first write wins),
    /// and appends a PlatformAudits row in the same transaction when the write lands.
    /// </summary>
    Task<OperationalPurgeExportCompletedResult> MarkExportCompletedAsync(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        string actorOid,
        string actorTid,
        Guid correlationId,
        CancellationToken cancellationToken = default);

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

/// <summary>Result of <c>purge_authorization_mint</c>.</summary>
public sealed record OperationalPurgeAuthorizationMintResult(
    Guid AuthorizationId,
    Guid AuditId,
    DateTime ApprovedAt,
    DateTime ExpiresAt,
    Guid ApprovedBy);

/// <summary>Result of <c>purge_state_mark_export_completed</c>.</summary>
public sealed record OperationalPurgeExportCompletedResult(
    bool WasSet,
    Guid? AuditId,
    DateTime? ExportCompletedAt,
    bool Rearmed);

/// <summary>Result of a gated delete batch.</summary>
public sealed record DestructiveBatchResult(bool GatePassed, string? GateErrorCode, int Deleted);
