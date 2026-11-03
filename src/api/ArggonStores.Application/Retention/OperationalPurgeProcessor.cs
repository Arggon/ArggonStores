using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Retention;

/// <summary>
/// #1003b operational purge (design-1003 §§6–8). Gates every run; archive-verify before
/// deletes; dry-run default. Real purge needs an unexpired, unconsumed
/// <see cref="OperationalPurgeAuthorization"/> (Security P2-1) — config never arms deletes.
/// Never touches fiscal archive rows, MerchantAgreement*, or Stores hard-delete.
/// Call under RunAs(storeId).
/// </summary>
public sealed class OperationalPurgeProcessor : IOperationalPurgeProcessor
{
    public const string ActorJobId = "system:operational-purge";

    private readonly RetentionOptions _options;
    private readonly IOperationalPurgeRepository _repo;
    private readonly ILogger<OperationalPurgeProcessor> _logger;

    public OperationalPurgeProcessor(
        IOptions<RetentionOptions> options,
        IOperationalPurgeRepository repo,
        ILogger<OperationalPurgeProcessor> logger)
    {
        _options = options.Value;
        _repo = repo;
        _logger = logger;
    }

    public async Task ProcessStoreAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        if (!_options.OperationalPurgeEnabled)
            return;

        if (nowUtc.Kind != DateTimeKind.Utc)
            nowUtc = DateTime.SpecifyKind(nowUtc.ToUniversalTime(), DateTimeKind.Utc);

        var correlationId = Guid.NewGuid();
        var dryRun = _options.OperationalPurgeDryRun;
        // Real deletes only when Enabled + !DryRun + authorization (consumed below). Config never arms.
        var wantDestructive = _options.OperationalPurgeEnabled && !_options.OperationalPurgeDryRun;

        var state = await _repo.GetPurgeStateAsync(storeId, cancellationToken);
        if (state?.IsAlreadyPurged == true)
        {
            await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.SkippedAlreadyPurged, null, nowUtc, correlationId, true, null, dryRun, cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        var store = await _repo.GetStoreAsync(storeId, cancellationToken);
        if (store is null)
            return;

        var (subStatus, suspendedSince) = await _repo.GetSubscriptionClockAsync(storeId, cancellationToken);
        var retentionDays = Math.Max(1, _options.OperationalPurgeDaysAfterSuspend);
        var eligibleAt = suspendedSince?.AddDays(retentionDays);

        // Ensure purge state row exists (DEFINER create) — skip on dry-run (no state transitions).
        if (state is null && suspendedSince is { } sus && !dryRun)
        {
            await _repo.EnsurePendingAsync(storeId, sus, sus.AddDays(retentionDays), cancellationToken);
            state = await _repo.GetPurgeStateAsync(storeId, cancellationToken);
        }

        // ── Gates (re-check every batch / every run) ─────────────────────────

        string? gateFail = null;
        if (store.LegalHold)
            gateFail = OperationalPurgeStepAudit.ErrorCodes.LegalHold;
        else if (state?.ExportCompletedAt is null)
            gateFail = OperationalPurgeStepAudit.ErrorCodes.ExportMissing;
        else if (suspendedSince is null || !state.IsSameEpisode(suspendedSince.Value))
            // Fail closed: prior-episode export must not unlock a new suspension.
            gateFail = OperationalPurgeStepAudit.ErrorCodes.ExportMissing;
        else if (subStatus != SubscriptionStatus.Suspended && subStatus != SubscriptionStatus.Cancelled)
            gateFail = OperationalPurgeStepAudit.ErrorCodes.NotSuspended;
        else if (eligibleAt is null || nowUtc < eligibleAt.Value)
            gateFail = OperationalPurgeStepAudit.ErrorCodes.NotEligible;

        await AuditAsync(
            storeId,
            OperationalPurgeStepAudit.Steps.GateCheck,
            JsonSerializer.Serialize(new
            {
                legalHold = store.LegalHold,
                exportCompleted = state?.ExportCompletedAt is not null,
                status = subStatus?.ToString(),
                eligibleAt,
                dryRun,
                wantDestructive,
            }),
            nowUtc,
            correlationId,
            success: gateFail is null,
            errorCode: gateFail,
            dryRun,
            cancellationToken);

        if (gateFail is not null)
        {
            // Dry-run: audit only — no MarkFailed (Security P3: no state transitions).
            if (!dryRun && state is not null && state.Status != OperationalPurgeStatus.Failed && state.Status != OperationalPurgeStatus.Purged)
            {
                await TransitionAsync(
                    storeId, state, "mark_failed",
                    OperationalPurgeStepAudit.Steps.GateCheck, null, null, nowUtc, cancellationToken);
            }
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        // ── Dry-run: write nothing (no FiscalArchive, no MarkArchived, no deletes) ──
        if (dryRun)
        {
            await AuditAsync(
                storeId,
                OperationalPurgeStepAudit.Steps.SkippedDryRun,
                JsonSerializer.Serialize(new { plannedDeletes = _repo.DeleteOrder, status = state?.Status.ToString() }),
                nowUtc,
                correlationId,
                true,
                null,
                dryRun: true,
                cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Operational purge dry-run for store {StoreId}; no writes (gates passed)",
                storeId);
            return;
        }

        // state must exist past dry-run for real path
        if (state is null)
        {
            await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.GateCheck, null, nowUtc, correlationId, false,
                OperationalPurgeStepAudit.ErrorCodes.ExportMissing, false, cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        // ── Authorization (Security P2-1) ─────────────────────────────────────
        if (wantDestructive && state.ConsumedAuthorizationId is null)
        {
            var auth = await _repo.FindAvailableAuthorizationAsync(storeId, nowUtc, cancellationToken);
            if (auth is null)
            {
                await AuditAsync(
                    storeId,
                    OperationalPurgeStepAudit.Steps.GateCheck,
                    null,
                    nowUtc,
                    correlationId,
                    false,
                    OperationalPurgeStepAudit.ErrorCodes.AuthorizationMissing,
                    false,
                    cancellationToken);
                await _repo.SaveChangesAsync(cancellationToken);
                _logger.LogWarning(
                    "Operational purge abort store {StoreId}: no unexpired OperationalPurgeAuthorization (1003b-auth follow-up)",
                    storeId);
                return;
            }

            var consumed = await _repo.TryConsumeAuthorizationAsync(auth.Id, storeId, correlationId, nowUtc, cancellationToken);
            if (!consumed)
            {
                await AuditAsync(
                    storeId,
                    OperationalPurgeStepAudit.Steps.GateCheck,
                    null,
                    nowUtc,
                    correlationId,
                    false,
                    OperationalPurgeStepAudit.ErrorCodes.AuthorizationConsumed,
                    false,
                    cancellationToken);
                await _repo.SaveChangesAsync(cancellationToken);
                return;
            }

            await TransitionAsync(
                storeId, state, "record_authorization_consumed",
                null, null, auth.Id, nowUtc, cancellationToken);
            await AuditAsync(
                storeId,
                OperationalPurgeStepAudit.Steps.AuthorizationConsume,
                JsonSerializer.Serialize(new { authorizationId = auth.Id }),
                nowUtc,
                correlationId,
                true,
                null,
                false,
                cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
        }
        if (!wantDestructive)
        {
            await AuditAsync(
                storeId,
                OperationalPurgeStepAudit.Steps.SkippedDryRun,
                null,
                nowUtc,
                correlationId,
                true,
                OperationalPurgeStepAudit.ErrorCodes.DestructiveDenied,
                true,
                cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        // ── M2 crash-resume: Status branch ────────────────────────────────────
        switch (state.Status)
        {
            case OperationalPurgeStatus.Pending:
            case OperationalPurgeStatus.Failed:
            case OperationalPurgeStatus.Archiving:
                if (!await RunArchivePhaseAsync(store, state, storeId, nowUtc, correlationId, cancellationToken))
                    return;
                await RunPurgePhaseAsync(storeId, state, nowUtc, correlationId, retentionDays, cancellationToken);
                break;

            case OperationalPurgeStatus.Archived:
            case OperationalPurgeStatus.Purging:
                await RunPurgePhaseAsync(storeId, state, nowUtc, correlationId, retentionDays, cancellationToken);
                break;

            case OperationalPurgeStatus.Purged:
                return;

            default:
                _logger.LogWarning("Operational purge: unknown status {Status} for store {StoreId}", state.Status, storeId);
                return;
        }
    }

    private async Task<bool> RunArchivePhaseAsync(
        Store store,
        StoreOperationalPurgeState state,
        Guid storeId,
        DateTime nowUtc,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        await TransitionAsync(storeId, state, "begin_archiving", null, null, null, nowUtc, cancellationToken);
        await _repo.SaveChangesAsync(cancellationToken);

        var fiscalYearEnd = ResolveFiscalYearEnd(nowUtc);
        var retainUntil = FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, _options.FiscalArchiveYears);
        FiscalArchiveGuards.ValidateRetainUntilFormula(fiscalYearEnd, retainUntil, _options.FiscalArchiveYears);

        var archiveCounts = await _repo.ArchiveFiscalAsync(
            storeId,
            store.Cuit,
            store.LegalName,
            store.Address,
            fiscalYearEnd,
            retainUntil,
            nowUtc,
            cancellationToken);

        await AuditAsync(
            storeId,
            OperationalPurgeStepAudit.Steps.ArchiveCopy,
            JsonSerializer.Serialize(archiveCounts),
            nowUtc,
            correlationId,
            true,
            null,
            false,
            cancellationToken);

        var verified = await _repo.VerifyArchiveCountsAsync(storeId, archiveCounts, cancellationToken);
        await AuditAsync(
            storeId,
            OperationalPurgeStepAudit.Steps.ArchiveVerify,
            JsonSerializer.Serialize(archiveCounts),
            nowUtc,
            correlationId,
            verified,
            verified ? null : OperationalPurgeStepAudit.ErrorCodes.ArchiveVerifyFailed,
            false,
            cancellationToken);

        if (!verified)
        {
            await TransitionAsync(
                storeId, state, "mark_failed",
                OperationalPurgeStepAudit.Steps.ArchiveVerify, JsonSerializer.Serialize(archiveCounts), null, nowUtc, cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            return false;
        }

        await TransitionAsync(
            storeId, state, "mark_archived",
            OperationalPurgeStepAudit.Steps.ArchiveVerify, JsonSerializer.Serialize(archiveCounts), null, nowUtc, cancellationToken);
        await _repo.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task RunPurgePhaseAsync(
        Guid storeId,
        StoreOperationalPurgeState state,
        DateTime nowUtc,
        Guid correlationId,
        int retentionDays,
        CancellationToken cancellationToken)
    {
        if (state.Status == OperationalPurgeStatus.Archived)
        {
            await TransitionAsync(storeId, state, "begin_purging", null, null, null, nowUtc, cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
        }

        var batchSize = Math.Clamp(_options.PurgeDeleteBatchSize <= 0 ? 1000 : _options.PurgeDeleteBatchSize, 1, 5000);
        var deleteTotals = new Dictionary<string, int>(StringComparer.Ordinal);

        var startIndex = 0;
        if (state.LastCompletedStep is { } completed
            && completed.StartsWith(OperationalPurgeStepAudit.Steps.DeleteBatchPrefix, StringComparison.Ordinal))
        {
            var completedTable = completed[OperationalPurgeStepAudit.Steps.DeleteBatchPrefix.Length..];
            var idx = _repo.DeleteOrder.ToList().IndexOf(completedTable);
            if (idx >= 0)
                startIndex = idx + 1;
        }

        for (var i = startIndex; i < _repo.DeleteOrder.Count; i++)
        {
            var table = _repo.DeleteOrder[i];
            var totalForTable = 0;
            int deleted;
            do
            {
                var result = await _repo.DeleteBatchGuardedAsync(
                    storeId, table, batchSize, retentionDays, nowUtc, cancellationToken);
                if (!result.GatePassed)
                {
                    var step = OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + table;
                    await TransitionAsync(storeId, state, "mark_failed", step, null, null, nowUtc, cancellationToken);
                    await AuditAsync(
                        storeId,
                        OperationalPurgeStepAudit.Steps.GateCheck,
                        null,
                        nowUtc,
                        correlationId,
                        false,
                        result.GateErrorCode,
                        false,
                        cancellationToken);
                    await _repo.SaveChangesAsync(cancellationToken);
                    return;
                }

                deleted = result.Deleted;
                totalForTable += deleted;
            }
            while (deleted >= batchSize);

            deleteTotals[table] = totalForTable;
            var doneStep = OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + table;
            await TransitionAsync(
                storeId, state, "checkpoint",
                doneStep, JsonSerializer.Serialize(deleteTotals), null, nowUtc, cancellationToken);
            await AuditAsync(
                storeId,
                doneStep,
                JsonSerializer.Serialize(new { deleted = totalForTable }),
                nowUtc,
                correlationId,
                true,
                null,
                false,
                cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
        }

        var tombstoneGate = await _repo.LockStoreAndEvaluateGatesAsync(storeId, retentionDays, nowUtc, cancellationToken);
        if (tombstoneGate is not null)
        {
            await TransitionAsync(
                storeId, state, "mark_failed",
                OperationalPurgeStepAudit.Steps.Tombstone, null, null, nowUtc, cancellationToken);
            await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.GateCheck, null, nowUtc, correlationId, false, tombstoneGate, false, cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        await _repo.DeactivateStoreUsersAsync(storeId, cancellationToken);
        await _repo.TombstoneStoreAsync(storeId, cancellationToken);
        await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.Tombstone, null, nowUtc, correlationId, true, null, false, cancellationToken);

        await TransitionAsync(
            storeId, state, "mark_purged",
            OperationalPurgeStepAudit.Steps.Complete, JsonSerializer.Serialize(deleteTotals), null, nowUtc, cancellationToken);
        await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.Complete, JsonSerializer.Serialize(deleteTotals), nowUtc, correlationId, true, null, false, cancellationToken);
        await _repo.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Operational purge completed for store {StoreId}; correlation {CorrelationId}",
            storeId,
            correlationId);
    }


    /// <summary>
    /// Persist via DEFINER then keep the in-memory snapshot in sync for control flow.
    /// Domain methods validate locally; SQL re-validates under the migrator role.
    /// </summary>
    private async Task TransitionAsync(
        Guid storeId,
        StoreOperationalPurgeState state,
        string action,
        string? lastStep,
        string? countsJson,
        Guid? authorizationId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        // Local validate first (same rules as SQL) so tests get DomainValidationException shapes.
        switch (action)
        {
            case "begin_archiving":
                state.BeginArchiving(nowUtc);
                break;
            case "mark_archived":
                state.MarkArchived(lastStep!, countsJson, nowUtc);
                break;
            case "begin_purging":
                state.BeginPurging(nowUtc);
                break;
            case "mark_purged":
                state.MarkPurged(lastStep!, countsJson, nowUtc);
                break;
            case "mark_failed":
                state.MarkFailed(lastStep!, countsJson, nowUtc);
                break;
            case "checkpoint":
                state.Checkpoint(lastStep!, countsJson, nowUtc);
                break;
            case "record_authorization_consumed":
                state.RecordAuthorizationConsumed(authorizationId!.Value, nowUtc);
                break;
            default:
                throw new InvalidOperationException($"Unknown purge state action '{action}'.");
        }

        await _repo.ApplyTransitionAsync(
            storeId, action, lastStep, countsJson, authorizationId, cancellationToken);
    }

    private static DateOnly ResolveFiscalYearEnd(DateTime nowUtc)
    {
        // Argentina calendar year-end provisional until contador confirms (Q1).
        var year = nowUtc.Year;
        return new DateOnly(year, 12, 31);
    }

    private async Task AuditAsync(
        Guid storeId,
        string step,
        string? countsJson,
        DateTime nowUtc,
        Guid correlationId,
        bool success,
        string? errorCode,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        var audit = OperationalPurgeStepAudit.Create(
            storeId, step, countsJson, nowUtc, ActorJobId, correlationId, success, errorCode, dryRun);
        await _repo.AddAuditAsync(audit, cancellationToken);
    }
}
