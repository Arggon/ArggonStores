using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing.Receptor;

/// <summary>
/// PostgreSQL persistence for the #974 receptor profile (<c>Stores.Receptor*</c> columns) and the
/// once-only receptor re-queue on <c>SubscriptionInvoiceHooks</c>. Every write is a single
/// conditional UPDATE, so concurrent saves are safe: the version check and the
/// "never re-queued" guard run inside the database.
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
                     && h.Status == SubscriptionInvoiceHookStatus.Failed
                     && h.LastErrorCode == PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
                cancellationToken);

    public async Task<IReadOnlyList<ReceptorRequeueCandidate>> ListRequeueCandidatesAsync(
        Guid storeId,
        CancellationToken cancellationToken = default) =>
        await _db.SubscriptionInvoiceHooks
            .AsNoTracking()
            .Where(h => h.StoreId == storeId
                        && h.Status == SubscriptionInvoiceHookStatus.Failed
                        && h.LastErrorCode == PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing
                        && h.ReceptorRequeuedAt == null)
            .OrderBy(h => h.CreatedAt)
            .Select(h => new ReceptorRequeueCandidate(h.Id, h.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<bool> TryRequeueAsync(Guid hookId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        // Pending + UpdatedAt = now → claimable on the next sweep (UpdatedAt is the claim lease).
        var rows = await RequeueGuard(hookId)
            .ExecuteUpdateAsync(set => set
                    .SetProperty(h => h.Status, SubscriptionInvoiceHookStatus.Pending)
                    .SetProperty(h => h.LastErrorCode, (string?)null)
                    .SetProperty(h => h.ReceptorRequeuedAt, now)
                    .SetProperty(h => h.UpdatedAt, now),
                cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TryFlagManualReviewAsync(
        Guid hookId,
        string manualReviewCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manualReviewCode);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var rows = await RequeueGuard(hookId)
            .ExecuteUpdateAsync(set => set
                    .SetProperty(h => h.LastErrorCode, manualReviewCode)
                    .SetProperty(h => h.ReceptorRequeuedAt, now)
                    .SetProperty(h => h.UpdatedAt, now),
                cancellationToken);
        return rows == 1;
    }

    private IQueryable<Domain.Entities.SubscriptionInvoiceHook> RequeueGuard(Guid hookId) =>
        _db.SubscriptionInvoiceHooks.Where(h =>
            h.Id == hookId
            && h.Status == SubscriptionInvoiceHookStatus.Failed
            && h.LastErrorCode == PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing
            && h.ReceptorRequeuedAt == null);
}
