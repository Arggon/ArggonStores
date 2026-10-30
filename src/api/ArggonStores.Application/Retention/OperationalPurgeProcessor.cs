using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Retention;

/// <summary>
/// #1003b operational purge (design-1003 §§6–8). Gates every run; archive-verify before
/// deletes; dry-run default; real purge needs break-glass. Never touches fiscal archive
/// rows, MerchantAgreement*, or Stores hard-delete. Call under RunAs(storeId).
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
        var dryRun = _options.OperationalPurgeDryRun || !_options.BreakGlassDestructivePurge;
        // Real deletes only when Enabled + !DryRun + BreakGlass.
        var allowDestructive = _options.OperationalPurgeEnabled
            && !_options.OperationalPurgeDryRun
            && _options.BreakGlassDestructivePurge;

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

        // Ensure purge state row exists (idempotent create).
        if (state is null && suspendedSince is { } sus)
        {
            state = StoreOperationalPurgeState.CreatePending(storeId, sus, sus.AddDays(retentionDays), nowUtc);
            await _repo.AddPurgeStateAsync(state, cancellationToken);
        }

        // ── Gates (re-check every batch / every run) ─────────────────────────
        string? gateFail = null;
        if (store.LegalHold)
            gateFail = OperationalPurgeStepAudit.ErrorCodes.LegalHold;
        else if (state?.ExportCompletedAt is null)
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
                allowDestructive,
            }),
            nowUtc,
            correlationId,
            success: gateFail is null,
            errorCode: gateFail,
            dryRun,
            cancellationToken);

        if (gateFail is not null)
        {
            if (state is not null && state.Status != OperationalPurgeStatus.Failed && state.Status != OperationalPurgeStatus.Purged)
                state.MarkFailed(OperationalPurgeStepAudit.Steps.GateCheck, null, nowUtc);
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        // Sync SuspendedAt/Eligible if state was created earlier with stale clock — leave as-is; eligibility uses live subscription clock above.

        // ── Archive ──────────────────────────────────────────────────────────
        state!.BeginArchiving(nowUtc);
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
            dryRun,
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
            dryRun,
            cancellationToken);

        if (!verified)
        {
            state.MarkFailed(OperationalPurgeStepAudit.Steps.ArchiveVerify, JsonSerializer.Serialize(archiveCounts), nowUtc);
            await _repo.SaveChangesAsync(cancellationToken);
            return;
        }

        state.MarkArchived(OperationalPurgeStepAudit.Steps.ArchiveVerify, JsonSerializer.Serialize(archiveCounts), nowUtc);
        await _repo.SaveChangesAsync(cancellationToken);

        if (!allowDestructive)
        {
            await AuditAsync(
                storeId,
                OperationalPurgeStepAudit.Steps.SkippedDryRun,
                JsonSerializer.Serialize(new { plannedDeletes = _repo.DeleteOrder, archiveCounts }),
                nowUtc,
                correlationId,
                true,
                allowDestructive ? null : (_options.OperationalPurgeDryRun ? null : OperationalPurgeStepAudit.ErrorCodes.DestructiveDenied),
                dryRun: true,
                cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Operational purge dry-run/plan for store {StoreId}; no deletes (DryRun={DryRun} BreakGlass={BreakGlass})",
                storeId,
                _options.OperationalPurgeDryRun,
                _options.BreakGlassDestructivePurge);
            return;
        }

        // ── Destructive purge ────────────────────────────────────────────────
        state.BeginPurging(nowUtc);
        await _repo.SaveChangesAsync(cancellationToken);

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
            // Re-check gates mid-job
            store = await _repo.GetStoreAsync(storeId, cancellationToken);
            if (store is null || store.LegalHold)
            {
                state.MarkFailed(OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + table, null, nowUtc);
                await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.GateCheck, null, nowUtc, correlationId, false, OperationalPurgeStepAudit.ErrorCodes.LegalHold, false, cancellationToken);
                await _repo.SaveChangesAsync(cancellationToken);
                return;
            }

            var (statusNow, _) = await _repo.GetSubscriptionClockAsync(storeId, cancellationToken);
            if (statusNow != SubscriptionStatus.Suspended && statusNow != SubscriptionStatus.Cancelled)
            {
                state.MarkFailed(OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + table, null, nowUtc);
                await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.GateCheck, null, nowUtc, correlationId, false, OperationalPurgeStepAudit.ErrorCodes.NotSuspended, false, cancellationToken);
                await _repo.SaveChangesAsync(cancellationToken);
                return;
            }

            var totalForTable = 0;
            int deleted;
            do
            {
                deleted = await _repo.DeleteBatchAsync(storeId, table, batchSize, cancellationToken);
                totalForTable += deleted;
            }
            while (deleted >= batchSize);

            deleteTotals[table] = totalForTable;
            var step = OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + table;
            state.Checkpoint(step, JsonSerializer.Serialize(deleteTotals), nowUtc);
            await AuditAsync(storeId, step, JsonSerializer.Serialize(new { deleted = totalForTable }), nowUtc, correlationId, true, null, false, cancellationToken);
            await _repo.SaveChangesAsync(cancellationToken);
        }

        await _repo.DeactivateStoreUsersAsync(storeId, cancellationToken);
        await _repo.TombstoneStoreAsync(storeId, cancellationToken);
        await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.Tombstone, null, nowUtc, correlationId, true, null, false, cancellationToken);

        state.MarkPurged(OperationalPurgeStepAudit.Steps.Complete, JsonSerializer.Serialize(deleteTotals), nowUtc);
        await AuditAsync(storeId, OperationalPurgeStepAudit.Steps.Complete, JsonSerializer.Serialize(deleteTotals), nowUtc, correlationId, true, null, false, cancellationToken);
        await _repo.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Operational purge completed for store {StoreId}; correlation {CorrelationId}",
            storeId,
            correlationId);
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
