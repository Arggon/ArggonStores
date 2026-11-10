using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing.Receptor;

/// <summary>
/// PostgreSQL persistence for the #974 receptor profile (<c>Stores.Receptor*</c> columns) and
/// NeedsReceptor promotion on <c>SubscriptionInvoiceHooks</c>. Every write is a single
/// conditional UPDATE, so concurrent saves are safe: the version check and the promotion
/// compare-and-swap (Id + StoreId + Status + CbteFch window) run inside the database.
/// </summary>
public sealed class ReceptorProfileRepository : IReceptorProfileRepository
{
    private readonly PosDbContext _db;

    public ReceptorProfileRepository(PosDbContext db) => _db = db;

    public async Task<ReceptorProfileSnapshot?> GetAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var row = await _db.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new
            {
                s.ReceptorConditionKey,
                s.ReceptorCondicionIvaId,
                s.ReceptorDocTipo,
                s.ReceptorDocNro,
                s.ReceptorName,
                s.ReceptorProfileVersion,
                s.Cuit,
                s.IvaCondition,
                s.LegalName,
            })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new ReceptorProfileSnapshot(
                row.ReceptorConditionKey,
                row.ReceptorCondicionIvaId,
                row.ReceptorDocTipo,
                row.ReceptorDocNro,
                row.ReceptorName,
                row.ReceptorProfileVersion,
                row.Cuit,
                row.IvaCondition?.ToString(),
                row.LegalName);
    }

    public async Task<int?> TrySaveAsync(
        Guid storeId,
        int expectedVersion,
        ReceptorProfileWrite write,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var rows = await _db.Stores
            .Where(s => s.Id == storeId && s.ReceptorProfileVersion == expectedVersion)
            .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.ReceptorConditionKey, write.ConditionKey)
                    .SetProperty(s => s.ReceptorCondicionIvaId, write.CondicionIvaId)
                    .SetProperty(s => s.ReceptorDocTipo, write.DocTipo)
                    .SetProperty(s => s.ReceptorDocNro, write.DocNro)
                    .SetProperty(s => s.ReceptorName, write.Name)
                    .SetProperty(s => s.ReceptorProfileVersion, s => s.ReceptorProfileVersion + 1)
                    .SetProperty(s => s.ReceptorUpdatedAt, now)
                    .SetProperty(s => s.UpdatedAt, now),
                cancellationToken);
        return rows == 1 ? expectedVersion + 1 : null;
    }

    public Task<bool> HasPendingReceptorFailureAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        _db.SubscriptionInvoiceHooks
            .AsNoTracking()
            .AnyAsync(
                h => h.StoreId == storeId
                     && h.Status == SubscriptionInvoiceHookStatus.NeedsReceptor
                     // Designer N1: only "data missing" counts. OUTSIDE_CBTEFCH_WINDOW hooks stay
                     // parked for ops review; the store cannot fix them by saving the profile again.
                     && h.LastErrorCode == PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
                cancellationToken);

    public async Task<IReadOnlyList<ReceptorRequeueCandidate>> ListRequeueCandidatesAsync(
        Guid storeId,
        CancellationToken cancellationToken = default) =>
        await _db.SubscriptionInvoiceHooks
            .AsNoTracking()
            .Where(h => h.StoreId == storeId
                        && h.Status == SubscriptionInvoiceHookStatus.NeedsReceptor)
            .OrderBy(h => h.CreatedAt)
            .Select(h => new ReceptorRequeueCandidate(h.Id, h.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<bool> TryPromoteAsync(
        Guid storeId,
        Guid hookId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var windowDays = PlatformCbteFchWindow.ServiceWindowDays;
        var pending = (int)SubscriptionInvoiceHookStatus.Pending;
        var needsReceptor = (int)SubscriptionInvoiceHookStatus.NeedsReceptor;
        // ART calendar dates, same basis as PlatformCbteFchWindow.ToIssueDate / the auto-issue path.
        // StoreId is required in the WHERE (Security P3 / Architect H2) even under RunAs(storeId).
        var rows = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "SubscriptionInvoiceHooks"
            SET "Status" = {pending},
                "LastErrorCode" = NULL,
                "ReceptorRequeuedAt" = {now},
                "UpdatedAt" = {now}
            WHERE "Id" = {hookId}
              AND "StoreId" = {storeId}
              AND "Status" = {needsReceptor}
              AND ABS(
                    ("CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date
                    - ({now} AT TIME ZONE 'America/Argentina/Buenos_Aires')::date
                  ) <= {windowDays}
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TryFlagManualReviewAsync(
        Guid storeId,
        Guid hookId,
        string manualReviewCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manualReviewCode);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var needsReceptor = (int)SubscriptionInvoiceHookStatus.NeedsReceptor;
        var rows = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "SubscriptionInvoiceHooks"
            SET "LastErrorCode" = {manualReviewCode},
                "ReceptorRequeuedAt" = {now},
                "UpdatedAt" = {now}
            WHERE "Id" = {hookId}
              AND "StoreId" = {storeId}
              AND "Status" = {needsReceptor}
              AND "LastErrorCode" IS DISTINCT FROM {manualReviewCode}
            """,
            cancellationToken);
        return rows == 1;
    }
}
