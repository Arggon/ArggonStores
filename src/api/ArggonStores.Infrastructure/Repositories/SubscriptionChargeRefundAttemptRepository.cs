using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class SubscriptionChargeRefundAttemptRepository : ISubscriptionChargeRefundAttemptRepository
{
    private readonly PosDbContext _db;

    public SubscriptionChargeRefundAttemptRepository(PosDbContext db) => _db = db;

    public Task AddAsync(SubscriptionChargeRefundAttempt attempt, CancellationToken cancellationToken = default)
    {
        _db.SubscriptionChargeRefundAttempts.Add(attempt);
        return Task.CompletedTask;
    }

    public async Task<SubscriptionChargeRefundAttempt> AddOrGetByIdempotencyKeyAsync(
        SubscriptionChargeRefundAttempt attempt,
        CancellationToken cancellationToken = default)
    {
        _db.SubscriptionChargeRefundAttempts.Add(attempt);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return attempt;
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.Entry(attempt).State = EntityState.Detached;
            var existing = await FindByIdempotencyKeyAsync(attempt.IdempotencyKey, cancellationToken)
                .ConfigureAwait(false);
            if (existing is null)
                throw;
            return existing;
        }
    }

    public Task<SubscriptionChargeRefundAttempt?> FindByChargeIdAsync(
        Guid subscriptionChargeId,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionChargeRefundAttempts
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(a => a.SubscriptionChargeId == subscriptionChargeId, cancellationToken);

    public Task<SubscriptionChargeRefundAttempt?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionChargeRefundAttempts
            .FirstOrDefaultAsync(a => a.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<IReadOnlyList<SubscriptionCharge>> ListRefundPendingChargesAsync(
        Guid? afterChargeId,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (take <= 0)
            return Array.Empty<SubscriptionCharge>();

        var q = _db.SubscriptionCharges.AsQueryable()
            .Where(c => c.RefundPending && c.Status == "Approved");
        if (afterChargeId is { } after)
            q = q.Where(c => c.Id.CompareTo(after) > 0);

        return await q
            .OrderBy(c => c.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SubscriptionChargeRefundAttempt>> ListOverdueAsync(
        DateTime deadlineUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (take <= 0)
            return Array.Empty<SubscriptionChargeRefundAttempt>();

        // Include Failed so permanent MP rejections still alert (Legal #1218 item 3).
        var open = new[]
        {
            SubscriptionChargeRefundAttemptStatus.Pending,
            SubscriptionChargeRefundAttemptStatus.Requested,
            SubscriptionChargeRefundAttemptStatus.Failed,
            SubscriptionChargeRefundAttemptStatus.Unknown,
        };
        var q = _db.SubscriptionChargeRefundAttempts.AsQueryable()
            .Where(a => open.Contains(a.Status) && a.CreatedAt <= deadlineUtc);
        if (afterId is { } after)
            q = q.Where(a => a.Id.CompareTo(after) > 0);

        return await q
            .OrderBy(a => a.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<bool> HasOtherRefundPendingAsync(
        Guid storeSubscriptionId,
        Guid excludeChargeId,
        CancellationToken cancellationToken = default) =>
        _db.SubscriptionCharges.AnyAsync(
            c => c.StoreSubscriptionId == storeSubscriptionId
                 && c.Id != excludeChargeId
                 && c.RefundPending
                 && c.Status == "Approved",
            cancellationToken);
}
