using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Webhooks;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArggonStores.Infrastructure.Repositories;

public class WebhookEventRepository : IWebhookEventRepository
{
    private readonly PosDbContext _context;
    private readonly WebhookRequeueOptions _requeueOptions;

    public WebhookEventRepository(PosDbContext context, IOptions<WebhookRequeueOptions>? requeueOptions = null)
    {
        _context = context;
        _requeueOptions = requeueOptions?.Value ?? new WebhookRequeueOptions();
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

    public async Task<WebhookRequeueResult> RequeueOnNewDeliveryAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
    {
        var provider = webhookEvent.Provider;
        var storeId = webhookEvent.StoreId;
        var reference = webhookEvent.ProviderReference;
        var payload = webhookEvent.RawPayload;
        var deliveryKey = WebhookRequeuePolicy.DeliveryKey(payload);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var stored = await _context.WebhookEvents
                .AsNoTracking()
                .Where(we => we.Provider == provider && we.StoreId == storeId && we.ProviderReference == reference)
                .Select(we => new { we.Id, we.Status, we.RawPayload, we.UpdatedAt, we.LockedUntil, we.RequeueCount, we.RequeueRequested })
                .SingleOrDefaultAsync(cancellationToken);

            if (stored is null || stored.Status == WebhookEventStatus.Failed)
            {
                return WebhookRequeueResult.NotEligible;
            }

            if (WebhookRequeuePolicy.DeliveryKey(stored.RawPayload) == deliveryKey)
            {
                return WebhookRequeueResult.Duplicate;
            }

            if (stored.Status == WebhookEventStatus.Pending
                || (stored.Status == WebhookEventStatus.Processing && stored.RequeueRequested))
            {
                return WebhookRequeueResult.Coalesced;
            }

            // #845: past the cap the event is throttled, never dropped (a real refund or
            // chargeback must still be processed); the processor resets the count when the
            // MP payment state changes.
            var atCap = stored.RequeueCount >= _requeueOptions.MaxRequeuesPerEvent;
            var interval = atCap ? _requeueOptions.CappedInterval : _requeueOptions.Cooldown;
            var nextCount = atCap ? stored.RequeueCount : stored.RequeueCount + 1;

            var now = DateTime.UtcNow;
            var id = stored.Id;
            var status = stored.Status;
            var updatedAt = stored.UpdatedAt;
            var lockedUntil = stored.LockedUntil;
            var count = stored.RequeueCount;
            var guarded = _context.WebhookEvents.Where(we => we.Id == id
                && we.Status == status
                && we.UpdatedAt == updatedAt
                && we.LockedUntil == lockedUntil
                && we.RequeueCount == count
                && !we.RequeueRequested);

            int affected;
            WebhookRequeueResult result;
            if (status == WebhookEventStatus.Processing)
            {
                // Never take over the in-flight lease: flag it; SaveOutcomeAsync requeues.
                affected = await guarded.ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(we => we.RequeueRequested, true)
                        .SetProperty(we => we.RequeueCount, nextCount)
                        .SetProperty(we => we.RawPayload, payload),
                    cancellationToken);
                result = atCap ? WebhookRequeueResult.Throttled : WebhookRequeueResult.Deferred;
            }
            else
            {
                var cooldownEnd = (updatedAt ?? DateTime.MinValue).Add(interval);
                DateTime? nextRetryAt = cooldownEnd > now ? WebhookEvent.TruncateToMicroseconds(cooldownEnd) : null;
                affected = await guarded.ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(we => we.Status, WebhookEventStatus.Pending)
                        .SetProperty(we => we.RawPayload, payload)
                        .SetProperty(we => we.RetryCount, 0)
                        .SetProperty(we => we.NextRetryAt, nextRetryAt)
                        .SetProperty(we => we.LockedUntil, (DateTime?)null)
                        .SetProperty(we => we.LastError, (string?)null)
                        .SetProperty(we => we.ProcessedAt, (DateTime?)null)
                        .SetProperty(we => we.RequeueCount, nextCount)
                        .SetProperty(we => we.UpdatedAt, now),
                    cancellationToken);
                result = atCap ? WebhookRequeueResult.Throttled : WebhookRequeueResult.Requeued;
            }

            if (affected == 1)
            {
                return result;
            }

            // A worker changed the row between the read and the write: re-read and decide again.
        }

        return WebhookRequeueResult.Contended;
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

        // #845: a delivery that arrived while this worker held the lease flagged the row;
        // a Processed outcome then becomes Pending so the new notification is handled.
        // A retry (already Pending) or a dead-letter (Failed) outcome just clears the flag.
        var requeue = status == WebhookEventStatus.Processed;
        var saveNow = DateTime.UtcNow;
        DateTime? requeueAt = WebhookEvent.TruncateToMicroseconds(saveNow.Add(_requeueOptions.Cooldown));
        DateTime? cappedRequeueAt = WebhookEvent.TruncateToMicroseconds(saveNow.Add(_requeueOptions.CappedInterval));
        var maxRequeues = _requeueOptions.MaxRequeuesPerEvent;

        // #845: a new MP payment state (fetched from the API, not the unsigned body) resets
        // the requeue cap; otherwise the stored count (which concurrent deliveries may have
        // raised) is left alone.
        var stateChanged = webhookEvent.ProviderStateChanged;
        var providerState = webhookEvent.LastProviderState;

        var affected = await _context.WebhookEvents
            .Where(we => we.Id == webhookEvent.Id
                && we.Status == WebhookEventStatus.Processing
                && we.LockedUntil == claimed)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(we => we.Status, we => requeue && we.RequeueRequested ? WebhookEventStatus.Pending : status)
                    .SetProperty(we => we.RetryCount, retryCount)
                    .SetProperty(we => we.NextRetryAt, we => requeue && we.RequeueRequested
                        ? (!stateChanged && we.RequeueCount >= maxRequeues ? cappedRequeueAt : requeueAt)
                        : nextRetryAt)
                    .SetProperty(we => we.LockedUntil, lockedUntil)
                    .SetProperty(we => we.LastError, lastError)
                    .SetProperty(we => we.UpdatedAt, updatedAt)
                    .SetProperty(we => we.ProcessedAt, we => requeue && we.RequeueRequested ? null : processedAt)
                    .SetProperty(we => we.RequeueRequested, false)
                    .SetProperty(we => we.RequeueCount, we => stateChanged ? 0 : we.RequeueCount)
                    .SetProperty(we => we.LastProviderState, we => providerState ?? we.LastProviderState),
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


    public async Task<bool> TryInsertPlatformSubscriptionInboxAsync(
        string providerReference,
        string rawPayload,
        DateTime createdAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(providerReference))
            throw new ArgumentException("Provider reference is required.", nameof(providerReference));
        if (string.IsNullOrWhiteSpace(rawPayload))
            throw new ArgumentException("Raw payload is required.", nameof(rawPayload));

        // Provider string must match PlatformSubscriptionWebhookMatrix.Provider.
        const string provider = "MercadoPago.Subscription";
        var id = Guid.NewGuid();
        var reference = providerReference.Trim();
        // Pending = 0. StoreId NULL so the partial unique (Provider, ProviderReference)
        // WHERE StoreId IS NULL applies. ON CONFLICT DO NOTHING avoids 23505 aborting
        // the ambient transaction (Data decision on #973 PD2).
        var rows = await _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "WebhookEvents" ("Id", "Provider", "ProviderReference", "StoreId", "RawPayload", "Status", "RetryCount", "RequeueCount", "CreatedAt")
            VALUES ({id}, {provider}, {reference}, NULL, {rawPayload}, 0, 0, 0, {createdAtUtc})
            ON CONFLICT ("Provider", "ProviderReference") WHERE "StoreId" IS NULL DO NOTHING
            """,
            cancellationToken);
        return rows > 0;
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
    {
        return ex.GetBaseException() is PostgresException postgresException
            && postgresException.SqlState == PostgresErrorCodes.UniqueViolation;
    }
}
