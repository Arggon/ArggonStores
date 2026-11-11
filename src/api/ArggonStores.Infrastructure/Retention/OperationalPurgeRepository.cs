using ArggonStores.Domain.Retention;
using ArggonStores.Domain.Exceptions;
using Npgsql;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Infrastructure.Retention;

/// <summary>
/// #1003b data access. Destructive deletes always include an explicit StoreId predicate
/// (ADR-0008 second check). PaymentTransaction deletes also filter <c>p.StoreId</c>
/// (denorm column, #1036 S4); other child rows still go through parent StoreId.
/// Never DELETE Stores, Users, fiscal archive, MerchantAgreement*, or OrderAttentionHistory
/// (Legal KEEP — see <see cref="OperationalPurgeOahPolicy"/>).
/// </summary>
public sealed class OperationalPurgeRepository : IOperationalPurgeRepository
{
    private readonly PosDbContext _db;
    private readonly ILogger<OperationalPurgeRepository> _logger;

    public OperationalPurgeRepository(PosDbContext db, ILogger<OperationalPurgeRepository>? logger = null)
    {
        _db = db;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<OperationalPurgeRepository>.Instance;
    }

    // Children first. Keys match DeleteBatchAsync switch.
    // OrderAttentionHistory intentionally absent — OperationalPurgeOahPolicy.KeepOrderAttentionHistory.
    public IReadOnlyList<string> DeleteOrder { get; } =
    [
        "SaleItems",
        "Sales",
        "CashTransactions",
        "CashShifts",
        "StockMovements",
        "PaymentTransactions",
        "EcommerceOrderItems",
        "EcommerceOrders",
        "EcommerceCartItems",
        "EcommerceCarts",
        "StoreProductPrices",
        "StoreInventories",
        "StoreProducts",
        "ProductPriceHistories",
        "StoreCustomers",
        "MercadoPagoOAuthStates",
        "WebhookEvents",
        "StoreSettings",
    ];

    public async Task<IReadOnlyList<Guid>> ListCandidateStoreIdsAsync(
        DateTime nowUtc,
        int retentionDays,
        Guid? afterStoreId,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var cutoff = nowUtc.AddDays(-retentionDays);
        // Pre-filter: no LegalHold; ExportCompletedAt set; not already Purged (Security P3 / Reviewer L3).
        var q =
            from s in _db.StoreSubscriptions.AsNoTracking()
            join store in _db.Stores.AsNoTracking() on s.StoreId equals store.Id
            join purge in _db.StoreOperationalPurgeStates.AsNoTracking() on s.StoreId equals purge.StoreId
            where (s.Status == SubscriptionStatus.Suspended || s.Status == SubscriptionStatus.Cancelled)
                  && s.SuspendedSince != null
                  && s.SuspendedSince <= cutoff
                  && !store.LegalHold
                  && purge.ExportCompletedAt != null
                  && purge.SuspendedAt == s.SuspendedSince
                  && purge.Status != OperationalPurgeStatus.Purged
            select s.StoreId;

        if (afterStoreId is { } after)
            q = q.Where(id => id.CompareTo(after) > 0);

        return await q.Distinct().OrderBy(id => id).Take(batchSize).ToListAsync(cancellationToken);
    }

    public Task<Store?> GetStoreAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        _db.Stores.FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);

    public async Task<(SubscriptionStatus? Status, DateTime? SuspendedSince)> GetSubscriptionClockAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.StoreSubscriptions.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .Select(s => new { s.Status, s.SuspendedSince })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? (null, null) : (row.Status, row.SuspendedSince);
    }

    public Task<StoreOperationalPurgeState?> GetPurgeStateAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        // AsNoTracking: app role cannot UPDATE this table; mutations persist via DEFINER only.
        _db.StoreOperationalPurgeStates.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken);

    public async Task EnsurePendingAsync(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        CancellationToken cancellationToken = default)
    {
        var storeIdText = storeId.ToString("D");
        var suspended = DateTime.SpecifyKind(suspendedAtUtc, DateTimeKind.Utc);
        var eligible = DateTime.SpecifyKind(purgeEligibleAtUtc, DateTimeKind.Utc);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.store_id', {storeIdText}, true);",
                cancellationToken);
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                SELECT public.purge_state_ensure_pending(
                    {storeId},
                    {suspended},
                    {eligible});
                """,
                cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex.GetBaseException() is PostgresException pg)
        {
            await tx.RollbackAsync(cancellationToken);
            if (pg.SqlState == "P0002"
                || (pg.MessageText?.Contains("Store not found", StringComparison.Ordinal) == true))
            {
                throw new DomainValidationException("Store not found.");
            }

            if (pg.SqlState == "22023")
            {
                _logger.LogWarning(
                    "purge_state_ensure_pending rejected with SqlState {SqlState}: {PgMessage}",
                    pg.SqlState,
                    pg.MessageText);
                throw new DomainValidationException("Invalid purge authorization request.");
            }

            throw;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task ApplyTransitionAsync(
        Guid storeId,
        string action,
        string? lastStep,
        string? countsJson,
        Guid? authorizationId,
        CancellationToken cancellationToken = default)
    {
        var storeIdText = storeId.ToString("D");
        var actionText = action ?? string.Empty;
        // Npgsql rejects null for non-nullable string interp in some paths; empty → SQL NULL via NULLIF in fn.
        var step = lastStep;
        var counts = countsJson;
        var authId = authorizationId;

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.store_id', {storeIdText}, true);",
                cancellationToken);
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                SELECT public.purge_state_transition(
                    {storeId},
                    {actionText},
                    {step},
                    {counts},
                    {authId});
                """,
                cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex.GetBaseException() is PostgresException pg)
        {
            await tx.RollbackAsync(cancellationToken);
            if (pg.SqlState == "P0002"
                || (pg.MessageText?.Contains("missing", StringComparison.OrdinalIgnoreCase) == true))
            {
                throw new DomainValidationException("StoreOperationalPurgeStates row missing.");
            }

            if (pg.SqlState == "22023")
            {
                _logger.LogWarning(
                    "purge_state_transition rejected with SqlState {SqlState}: {PgMessage}",
                    pg.SqlState,
                    pg.MessageText);
                throw new DomainValidationException("Invalid purge authorization request.");
            }

            throw;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default) =>
        await _db.OperationalPurgeStepAudits.AddAsync(audit, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);

    public Task<OperationalPurgeAuthorization?> FindAvailableAuthorizationAsync(
        Guid storeId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        _db.OperationalPurgeAuthorizations
            .Where(a => a.StoreId == storeId && a.ConsumedAt == null && a.ExpiresAt > nowUtc)
            .OrderBy(a => a.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<OperationalPurgeAuthorizationMintResult> MintAuthorizationAsync(
        Guid storeId,
        string reason,
        string actorOid,
        string actorTid,
        long? authTime,
        string? amrSummary,
        string? acrsSummary,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        // SECURITY DEFINER mint — arggon_app has EXECUTE only, no table INSERT (Security P2).
        // H1: bind transaction-local app.store_id GUC (set under RunAs(storeId) mint path).
        var storeIdText = storeId.ToString("D");
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('app.store_id', {storeIdText}, true);",
            cancellationToken);

        try
        {
            var rows = await _db.Database
                .SqlQuery<OperationalPurgeAuthorizationMintRow>(
                    $"""
                    SELECT *
                    FROM public.purge_authorization_mint(
                        {storeId},
                        {reason},
                        {actorOid},
                        {actorTid},
                        {authTime},
                        {amrSummary},
                        {acrsSummary},
                        {correlationId})
                    """)
                .ToListAsync(cancellationToken);

            var row = rows.Single();
            return new OperationalPurgeAuthorizationMintResult(
                row.AuthorizationId,
                row.AuditId,
                DateTime.SpecifyKind(row.ApprovedAt, DateTimeKind.Utc),
                DateTime.SpecifyKind(row.ExpiresAt, DateTimeKind.Utc),
                row.ApprovedBy);
        }
        catch (Exception ex) when (ex.GetBaseException() is PostgresException pg)
        {
            if (pg.SqlState == "P0002"
                || (pg.MessageText?.Contains("Store not found", StringComparison.Ordinal) == true))
            {
                throw new DomainValidationException("Store not found.");
            }

            if (pg.SqlState == "22023")
            {
                // Reviewer B: never echo pg.MessageText to clients; log detail server-side (no PII expected).
                _logger.LogWarning(
                    "purge_authorization_mint rejected with SqlState {SqlState}: {PgMessage}",
                    pg.SqlState,
                    pg.MessageText);
                throw new DomainValidationException("Invalid purge authorization request.");
            }

            throw;
        }
    }

    public async Task<OperationalPurgeExportCompletedResult> MarkExportCompletedAsync(
        Guid storeId,
        DateTime suspendedAtUtc,
        DateTime purgeEligibleAtUtc,
        string actorOid,
        string actorTid,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        // SECURITY DEFINER mark — arggon_app has EXECUTE only; no UPDATE on ExportCompletedAt.
        // H1: bind transaction-local app.store_id GUC (same pattern as purge_authorization_mint).
        // Must run inside a real transaction: set_config(..., is_local := true) is a no-op
        // outside a transaction block (PostgreSQL SET LOCAL semantics). Export HTTP path
        // does not use ExecuteInTransactionAsync the way PlatformAdmin mint does.
        var storeIdText = storeId.ToString("D");
        var suspended = DateTime.SpecifyKind(suspendedAtUtc, DateTimeKind.Utc);
        var eligible = DateTime.SpecifyKind(purgeEligibleAtUtc, DateTimeKind.Utc);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('app.store_id', {storeIdText}, true);",
                cancellationToken);

            var rows = await _db.Database
                .SqlQuery<OperationalPurgeExportCompletedRow>(
                    $"""
                    SELECT *
                    FROM public.purge_state_mark_export_completed(
                        {storeId},
                        {suspended},
                        {eligible},
                        {actorOid},
                        {actorTid},
                        {correlationId})
                    """)
                .ToListAsync(cancellationToken);

            var row = rows.Single();
            await tx.CommitAsync(cancellationToken);
            return new OperationalPurgeExportCompletedResult(
                row.WasSet,
                row.AuditId,
                row.CompletedAt is null
                    ? null
                    : DateTime.SpecifyKind(row.CompletedAt.Value, DateTimeKind.Utc),
                row.Rearmed);
        }
        catch (Exception ex) when (ex.GetBaseException() is PostgresException pg)
        {
            await tx.RollbackAsync(cancellationToken);
            if (pg.SqlState == "P0002"
                || (pg.MessageText?.Contains("Store not found", StringComparison.Ordinal) == true))
            {
                throw new DomainValidationException("Store not found.");
            }

            if (pg.SqlState == "22023")
            {
                _logger.LogWarning(
                    "purge_state_mark_export_completed rejected with SqlState {SqlState}: {PgMessage}",
                    pg.SqlState,
                    pg.MessageText);
                throw new DomainValidationException("Invalid purge authorization request.");
            }

            throw;
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private sealed class OperationalPurgeExportCompletedRow
    {
        public bool WasSet { get; set; }
        public Guid? AuditId { get; set; }
        public DateTime? CompletedAt { get; set; }
        public bool Rearmed { get; set; }
    }

    private sealed class OperationalPurgeAuthorizationMintRow
    {
        public Guid AuthorizationId { get; set; }
        public Guid AuditId { get; set; }
        public DateTime ApprovedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public Guid ApprovedBy { get; set; }
    }

    public async Task<bool> TryConsumeAuthorizationAsync(
        Guid authorizationId,
        Guid storeId,
        Guid runId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        // Atomic consume: unexpired, unconsumed, StoreId-bound (Security P2-1 + P3).
        // Ambient ITenantScoped filter also scopes StoreId under RunAs; explicit bind is defense in depth.
        var utc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        var updated = await _db.OperationalPurgeAuthorizations
            .Where(a =>
                a.Id == authorizationId
                && a.StoreId == storeId
                && a.ConsumedAt == null
                && a.ExpiresAt > utc)
            .ExecuteUpdateAsync(
                s => s.SetProperty(a => a.ConsumedAt, utc).SetProperty(a => a.RunId, runId),
                cancellationToken);
        return updated == 1;
    }

    public async Task<IReadOnlyDictionary<string, int>> ArchiveFiscalAsync(
        Guid storeId,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        var existingChargeSet = (await _db.FiscalArchiveBillingCharges.AsNoTracking()
            .Where(a => a.StoreId == storeId)
            .Select(a => a.SourceChargeId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var charges = await _db.SubscriptionCharges
            .Where(c => c.StoreId == storeId)
            .ToListAsync(cancellationToken);
        var newCharges = 0;
        foreach (var c in charges)
        {
            if (existingChargeSet.Contains(c.Id))
                continue;
            _db.FiscalArchiveBillingCharges.Add(FiscalArchiveBillingCharge.FromCharge(
                c, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc));
            newCharges++;
        }
        counts["FiscalArchiveBillingCharges"] = existingChargeSet.Count + newCharges;

        var existingEventSet = (await _db.FiscalArchiveBillingEvents.AsNoTracking()
            .Where(a => a.StoreId == storeId)
            .Select(a => a.SourceEventId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var events = await _db.StoreSubscriptionEvents
            .Where(e => e.StoreId == storeId)
            .ToListAsync(cancellationToken);
        var newEvents = 0;
        foreach (var e in events)
        {
            if (existingEventSet.Contains(e.Id))
                continue;
            _db.FiscalArchiveBillingEvents.Add(FiscalArchiveBillingEvent.FromEvent(
                e, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc));
            newEvents++;
        }
        counts["FiscalArchiveBillingEvents"] = existingEventSet.Count + newEvents;

        var existingPaySet = (await _db.FiscalArchiveMpPayments.AsNoTracking()
            .Where(a => a.StoreId == storeId && a.SourcePaymentTransactionId != null)
            .Select(a => a.SourcePaymentTransactionId!.Value)
            .ToListAsync(cancellationToken)).ToHashSet();

        var payments = await (
            from p in _db.PaymentTransactions
            where p.StoreId == storeId
            select p).ToListAsync(cancellationToken);
        var newPays = 0;
        foreach (var p in payments)
        {
            if (existingPaySet.Contains(p.Id))
                continue;
            _db.FiscalArchiveMpPayments.Add(FiscalArchiveMpPayment.FromStorefrontPayment(
                storeId, p, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc));
            newPays++;
        }
        counts["FiscalArchiveMpPayments"] = existingPaySet.Count + newPays;

        await _db.SaveChangesAsync(cancellationToken);
        return counts;
    }

    public async Task<bool> VerifyArchiveCountsAsync(
        Guid storeId,
        IReadOnlyDictionary<string, int> expected,
        CancellationToken cancellationToken = default)
    {
        var charges = await _db.FiscalArchiveBillingCharges.CountAsync(a => a.StoreId == storeId, cancellationToken);
        var events = await _db.FiscalArchiveBillingEvents.CountAsync(a => a.StoreId == storeId, cancellationToken);
        var pays = await _db.FiscalArchiveMpPayments.CountAsync(a => a.StoreId == storeId, cancellationToken);

        if (expected.TryGetValue("FiscalArchiveBillingCharges", out var ec) && charges < ec)
            return false;
        if (expected.TryGetValue("FiscalArchiveBillingEvents", out var ee) && events < ee)
            return false;
        if (expected.TryGetValue("FiscalArchiveMpPayments", out var ep) && pays < ep)
            return false;
        return true;
    }

    public async Task<DestructiveBatchResult> DeleteBatchGuardedAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await ApplyBatchTimeoutsAsync(cancellationToken);

        var gateError = await EvaluateGatesUnderLockAsync(storeId, retentionDays, nowUtc, cancellationToken);
        if (gateError is not null)
        {
            await tx.RollbackAsync(cancellationToken);
            return new DestructiveBatchResult(false, gateError, 0);
        }

        var deleted = await DeleteBatchCoreAsync(storeId, tableKey, batchSize, cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new DestructiveBatchResult(true, null, deleted);
    }

    public async Task<string?> LockStoreAndEvaluateGatesAsync(
        Guid storeId,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await ApplyBatchTimeoutsAsync(cancellationToken);
        var gateError = await EvaluateGatesUnderLockAsync(storeId, retentionDays, nowUtc, cancellationToken);
        if (gateError is null)
            await tx.CommitAsync(cancellationToken);
        else
            await tx.RollbackAsync(cancellationToken);
        return gateError;
    }

    private async Task ApplyBatchTimeoutsAsync(CancellationToken cancellationToken)
    {
        await _db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s';", cancellationToken);
        await _db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '60s';", cancellationToken);
    }

    private async Task<string?> EvaluateGatesUnderLockAsync(
        Guid storeId,
        int retentionDays,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        // Security P2-2: FOR UPDATE on Stores before destructive work / gate re-check.
        await _db.Database.ExecuteSqlAsync(
            $"""SELECT "Id" FROM "Stores" WHERE "Id" = {storeId} FOR UPDATE""",
            cancellationToken);

        // AsNoTracking: a mid-purge LegalHold set on another connection must be visible
        // even if this DbContext already tracked the Store from the start of the run (P2-2).
        var store = await _db.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);
        if (store is null)
            return OperationalPurgeStepAudit.ErrorCodes.NotEligible;
        if (store.LegalHold)
            return OperationalPurgeStepAudit.ErrorCodes.LegalHold;

        var state = await _db.StoreOperationalPurgeStates.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken);
        if (state?.ExportCompletedAt is null)
            return OperationalPurgeStepAudit.ErrorCodes.ExportMissing;

        var sub = await _db.StoreSubscriptions.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .Select(s => new { s.Status, s.SuspendedSince })
            .FirstOrDefaultAsync(cancellationToken);
        if (sub is null
            || (sub.Status != SubscriptionStatus.Suspended && sub.Status != SubscriptionStatus.Cancelled)
            || sub.SuspendedSince is null)
            return OperationalPurgeStepAudit.ErrorCodes.NotSuspended;

        // Fail closed: export must belong to the current suspension episode.
        if (state.SuspendedAt != sub.SuspendedSince.Value)
            return OperationalPurgeStepAudit.ErrorCodes.ExportMissing;

        var eligibleAt = sub.SuspendedSince.Value.AddDays(Math.Max(1, retentionDays));
        if (nowUtc < eligibleAt)
            return OperationalPurgeStepAudit.ErrorCodes.NotEligible;

        return null;
    }

    /// <summary>
    /// Orders retained with OAH (Legal KEEP). Isolated — flip with <see cref="OperationalPurgeOahPolicy"/>.
    /// </summary>
    private IQueryable<Guid> EcommerceOrderIdsPurgeable(Guid storeId)
    {
        // Legal KEEP (OperationalPurgeOahPolicy.KeepOrderAttentionHistory): exclude orders
        // that still have OAH. When the policy flips to PURGE, drop the Any(...) predicate
        // and put OrderAttentionHistory back in DeleteOrder (see policy remarks).
        return _db.EcommerceOrders
            .Where(o => o.StoreId == storeId
                        && !_db.OrderAttentionHistory.Any(h => h.OrderId == o.Id))
            .Select(o => o.Id);
    }

    private async Task<int> DeleteBatchCoreAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        CancellationToken cancellationToken)
    {
        // Defense-in-depth: OAH must stay out of DeleteOrder while KEEP is active.
        if (tableKey == OperationalPurgeOahPolicy.OrderAttentionHistoryTableKey)
            return 0;

        switch (tableKey)
        {
            case "SaleItems":
                {
                    var ids = await _db.SaleItems
                        .Where(i => _db.Sales.Any(s => s.Id == i.SaleId && s.StoreId == storeId))
                        .Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.SaleItems
                        .Where(i => ids.Contains(i.Id) && _db.Sales.Any(s => s.Id == i.SaleId && s.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "Sales":
                {
                    var ids = await _db.Sales.Where(s => s.StoreId == storeId).Select(s => s.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.Sales.Where(s => ids.Contains(s.Id) && s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "CashTransactions":
                {
                    var ids = await _db.CashTransactions
                        .Where(t => _db.CashShifts.Any(s => s.Id == t.CashShiftId && s.StoreId == storeId))
                        .Select(t => t.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.CashTransactions
                        .Where(t => ids.Contains(t.Id) && _db.CashShifts.Any(s => s.Id == t.CashShiftId && s.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "CashShifts":
                {
                    var ids = await _db.CashShifts.Where(s => s.StoreId == storeId).Select(s => s.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.CashShifts.Where(s => ids.Contains(s.Id) && s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StockMovements":
                {
                    var ids = await _db.StockMovements.Where(m => m.StoreId == storeId).Select(m => m.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StockMovements.Where(m => ids.Contains(m.Id) && m.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "PaymentTransactions":
                {
                    var purgeable = EcommerceOrderIdsPurgeable(storeId);
                    var ids = await _db.PaymentTransactions
                        .Where(p => p.StoreId == storeId && purgeable.Contains(p.EcommerceOrderId))
                        .Select(p => p.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.PaymentTransactions
                        .Where(p => ids.Contains(p.Id) && p.StoreId == storeId && purgeable.Contains(p.EcommerceOrderId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceOrderItems":
                {
                    var purgeable = EcommerceOrderIdsPurgeable(storeId);
                    var ids = await _db.EcommerceOrderItems
                        .Where(i => purgeable.Contains(i.EcommerceOrderId))
                        .Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceOrderItems
                        .Where(i => ids.Contains(i.Id) && purgeable.Contains(i.EcommerceOrderId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceOrders":
                {
                    var purgeable = EcommerceOrderIdsPurgeable(storeId);
                    var ids = await purgeable.Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceOrders
                        .Where(o => ids.Contains(o.Id) && o.StoreId == storeId)
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceCartItems":
                {
                    var ids = await _db.EcommerceCartItems
                        .Where(i => _db.EcommerceCarts.Any(c => c.Id == i.EcommerceCartId && c.StoreId == storeId))
                        .Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceCartItems
                        .Where(i => ids.Contains(i.Id) && _db.EcommerceCarts.Any(c => c.Id == i.EcommerceCartId && c.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceCarts":
                {
                    var ids = await _db.EcommerceCarts.Where(c => c.StoreId == storeId).Select(c => c.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceCarts.Where(c => ids.Contains(c.Id) && c.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreProductPrices":
                {
                    var ids = await _db.StoreProductPrices.Where(p => p.StoreId == storeId).Select(p => p.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreProductPrices.Where(p => ids.Contains(p.Id) && p.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreInventories":
                {
                    var ids = await _db.StoreInventories.Where(i => i.StoreId == storeId).Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreInventories.Where(i => ids.Contains(i.Id) && i.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreProducts":
                {
                    var ids = await _db.StoreProducts.Where(p => p.StoreId == storeId).Select(p => p.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreProducts.Where(p => ids.Contains(p.Id) && p.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "ProductPriceHistories":
                {
                    var ids = await _db.ProductPriceHistories.Where(h => h.StoreId == storeId).Select(h => h.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.ProductPriceHistories.Where(h => ids.Contains(h.Id) && h.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreCustomers":
                {
                    var ids = await _db.StoreCustomers.Where(c => c.StoreId == storeId).Select(c => c.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreCustomers.Where(c => ids.Contains(c.Id) && c.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "MercadoPagoOAuthStates":
                {
                    var ids = await _db.MercadoPagoOAuthStates.Where(s => s.StoreId == storeId).Select(s => s.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.MercadoPagoOAuthStates.Where(s => ids.Contains(s.Id) && s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "WebhookEvents":
                {
                    var ids = await _db.WebhookEvents.Where(w => w.StoreId == storeId).Select(w => w.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.WebhookEvents.Where(w => ids.Contains(w.Id) && w.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreSettings":
                return await _db.StoreSettings.Where(s => s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
            default:
                throw new InvalidOperationException($"Unknown purge table key: {tableKey}");
        }
    }

    /// <summary>Unguarded delete batch (tests / internal). Prefer <see cref="DeleteBatchGuardedAsync"/>.</summary>
    public Task<int> DeleteBatchAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        CancellationToken cancellationToken = default) =>
        DeleteBatchCoreAsync(storeId, tableKey, batchSize, cancellationToken);

    public async Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var store = await _db.Stores.FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);
        if (store is null)
            return;
        if (store.IsActive)
            store.Deactivate();
    }

    public async Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var users = await _db.Users.Where(u => u.StoreId == storeId && u.IsActive).ToListAsync(cancellationToken);
        foreach (var u in users)
            u.IsActive = false;
    }
}
