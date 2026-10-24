using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Infrastructure.Repositories;

public class WebhookEventRepository : IWebhookEventRepository
{
    private readonly PosDbContext _context;

    public WebhookEventRepository(PosDbContext context)
    {
        _context = context;
    }

    public async Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
    {
        // #864: a repeated delivery is the common case (every refund re-notifies the same
        // payment id). Check first so it doesn't hit the unique index, which made EF log an
        // Error with a full 23505 stack trace each time. The catch below still covers the
        // race where two deliveries pass the check together.
        // A null StoreId never collides on the index (NULLs are distinct), so only a
        // store-scoped event is checked.
        if (webhookEvent.StoreId is Guid storeId)
        {
            var provider = webhookEvent.Provider;
            var reference = webhookEvent.ProviderReference;
            var exists = await _context.WebhookEvents
                .AsNoTracking()
                .AnyAsync(
                    we => we.Provider == provider && we.StoreId == storeId && we.ProviderReference == reference,
                    cancellationToken);
            if (exists)
            {
                return false;
            }
        }

        try
        {
            await _context.WebhookEvents.AddAsync(webhookEvent, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _context.Entry(webhookEvent).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<bool> RequeueOnNewDeliveryAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
    {
        // Single guarded UPDATE: no schema change. Moving a Processing row back to Pending
        // makes the in-flight worker's conditional SaveOutcomeAsync match 0 rows (logged as
        // a lost lease); the event is then re-claimed and re-reads the MP truth. Every
        // order transition behind it is idempotent under the order row lock.
        var now = DateTime.UtcNow;
        var provider = webhookEvent.Provider;
        var storeId = webhookEvent.StoreId;
        var reference = webhookEvent.ProviderReference;
        var payload = webhookEvent.RawPayload;

        var affected = await _context.WebhookEvents
            .Where(we => we.Provider == provider
                && we.StoreId == storeId
                && we.ProviderReference == reference
                && (we.Status == WebhookEventStatus.Processed || we.Status == WebhookEventStatus.Processing)
                && we.RawPayload != payload)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(we => we.Status, WebhookEventStatus.Pending)
                    .SetProperty(we => we.RawPayload, payload)
                    .SetProperty(we => we.RetryCount, 0)
                    .SetProperty(we => we.NextRetryAt, (DateTime?)null)
                    .SetProperty(we => we.LockedUntil, (DateTime?)null)
                    .SetProperty(we => we.LastError, (string?)null)
                    .SetProperty(we => we.ProcessedAt, (DateTime?)null)
                    .SetProperty(we => we.UpdatedAt, now),
                cancellationToken);

        return affected > 0;
    }

    public async Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
        int batchSize,
        DateTime now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        var lockedUntil = WebhookEvent.TruncateToMicroseconds(now.Add(leaseDuration));

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            var claimedEvents = await _context.WebhookEvents
                .FromSql($"""
                    SELECT * FROM "WebhookEvents"
                    WHERE ("Status" = {(int)WebhookEventStatus.Pending} AND ("NextRetryAt" IS NULL OR "NextRetryAt" <= {now}))
                       OR ("Status" = {(int)WebhookEventStatus.Processing} AND "LockedUntil" < {now})
                    ORDER BY "CreatedAt"
                    LIMIT {batchSize}
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(cancellationToken);

            foreach (var webhookEvent in claimedEvents)
            {
                if (webhookEvent.Status == WebhookEventStatus.Pending)
                {
                    webhookEvent.MarkProcessing(lockedUntil);
                }
                else
                {
                    var entry = _context.Entry(webhookEvent);
                    entry.Property(we => we.Status).CurrentValue = WebhookEventStatus.Processing;
                    entry.Property(we => we.LockedUntil).CurrentValue = lockedUntil;
                    entry.Property(we => we.UpdatedAt).CurrentValue = DateTime.UtcNow;
                    webhookEvent.RecordClaim(lockedUntil);
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return claimedEvents;
        });
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
    {
        // Security P3 (#759): conditional write. Only the worker still holding the lease
        // it claimed (Status = Processing AND LockedUntil = claimed) may store the
        // outcome; if the lease expired and another worker reclaimed the event, this
        // write matches 0 rows and the newer outcome wins. Safe for an instance
        // detached by the payment transaction's ChangeTracker.Clear() (#746 round 4):
        // it is a set-based UPDATE by id, not a tracked SaveChanges.
        var claimed = webhookEvent.ClaimedLeaseUntil;
        if (claimed is null)
        {
            return false;
        }

        var status = webhookEvent.Status;
        var retryCount = webhookEvent.RetryCount;
        var nextRetryAt = webhookEvent.NextRetryAt;
        var lockedUntil = webhookEvent.LockedUntil;
        var lastError = webhookEvent.LastError;
        var updatedAt = webhookEvent.UpdatedAt;
        var processedAt = webhookEvent.ProcessedAt;

        var affected = await _context.WebhookEvents
            .Where(we => we.Id == webhookEvent.Id
                && we.Status == WebhookEventStatus.Processing
                && we.LockedUntil == claimed)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(we => we.Status, status)
                    .SetProperty(we => we.RetryCount, retryCount)
                    .SetProperty(we => we.NextRetryAt, nextRetryAt)
                    .SetProperty(we => we.LockedUntil, lockedUntil)
                    .SetProperty(we => we.LastError, lastError)
                    .SetProperty(we => we.UpdatedAt, updatedAt)
                    .SetProperty(we => we.ProcessedAt, processedAt),
                cancellationToken);

        // The outcome is in the database (or lost to a newer claim): never let a later
        // SaveChanges on this context re-write the tracked copy unconditionally.
        var entry = _context.Entry(webhookEvent);
        if (entry.State != EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }

        return affected == 1;
    }

    public async Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(Guid storeId, int take, CancellationToken cancellationToken = default)
    {
        // Store-scoped (#730): store-less events (StoreId null) never match a store.
        return await _context.WebhookEvents
            .AsNoTracking()
            .Where(we => we.Status == WebhookEventStatus.Failed && we.StoreId == storeId)
            .OrderByDescending(we => we.UpdatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<WebhookEvent?> GetByIdForStoreAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default)
    {
        // Store-scoped (#730): another store's or a store-less event is treated as not found.
        return await _context.WebhookEvents
            .SingleOrDefaultAsync(we => we.Id == id && we.StoreId == storeId, cancellationToken);
    }

    public async Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default)
    {
        var agedEvents = await _context.WebhookEvents
            .Where(we => we.Status == WebhookEventStatus.Processed
                && we.ProcessedAt != null
                && we.ProcessedAt < cutoff)
            .ToListAsync(cancellationToken);

        if (agedEvents.Count == 0)
        {
            return 0;
        }

        _context.WebhookEvents.RemoveRange(agedEvents);
        await _context.SaveChangesAsync(cancellationToken);

        return agedEvents.Count;
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        return ex.GetBaseException() is PostgresException postgresException
            && postgresException.SqlState == PostgresErrorCodes.UniqueViolation;
    }
}
