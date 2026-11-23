using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Retention;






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





    Task EnsurePendingAsync(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        CancellationToken cancellationToken = default);





    Task ApplyTransitionAsync(
        Guid storeId,
        string action,
        string? lastStep,
        string? countsJson,
        Guid? authorizationId,
        CancellationToken cancellationToken = default);

    Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);




    Task<OperationalPurgeAuthorization?> FindAvailableAuthorizationAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);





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







    Task<OperationalPurgeExportCompletedResult> MarkExportCompletedAsync(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        string actorOid,
        string actorTid,
        Guid correlationId,
        CancellationToken cancellationToken = default);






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





    Task<DestructiveBatchResult> DeleteBatchGuardedAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);




    Task<string?> LockStoreAndEvaluateGatesAsync(
        Guid storeId,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    IReadOnlyList<string> DeleteOrder { get; }

    Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default);
}


public sealed record OperationalPurgeAuthorizationMintResult(
    Guid AuthorizationId,
    Guid AuditId,
    DateTime ApprovedAt,
    DateTime ExpiresAt,
    Guid ApprovedBy);


public sealed record OperationalPurgeExportCompletedResult(
    bool WasSet,
    Guid? AuditId,
    DateTime? ExportCompletedAt,
    bool Rearmed);


public sealed record DestructiveBatchResult(bool GatePassed, string? GateErrorCode, int Deleted);
