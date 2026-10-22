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

    public async Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
        int batchSize,
        DateTime now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        var lockedUntil = now.Add(leaseDuration);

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

    public async Task SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
    {
        var entry = _context.Entry(webhookEvent);
        if (entry.State == EntityState.Detached)
        {
            // #746 round 4: the payment transaction clears the ChangeTracker, which
            // detaches the claimed event, so a plain SaveChanges silently wrote nothing
            // and the row stayed Processing until its lease expired. Reload by id and
            // copy the outcome onto the tracked row.
            var stored = await _context.WebhookEvents.FindAsync([webhookEvent.Id], cancellationToken);
            if (stored is null)
            {
                return;
            }

            _context.Entry(stored).CurrentValues.SetValues(webhookEvent);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(int take, CancellationToken cancellationToken = default)
    {
        return await _context.WebhookEvents
            .AsNoTracking()
            .Where(we => we.Status == WebhookEventStatus.Failed)
            .OrderByDescending(we => we.UpdatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<WebhookEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.WebhookEvents.FindAsync([id], cancellationToken);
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
