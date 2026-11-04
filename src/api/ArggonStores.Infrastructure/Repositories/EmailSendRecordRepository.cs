using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public sealed class EmailSendRecordRepository : IEmailSendRecordRepository
{
    private readonly PosDbContext _db;

    public EmailSendRecordRepository(PosDbContext db) => _db = db;

    public async Task AddAsync(EmailSendRecord record, CancellationToken cancellationToken = default) =>
        await _db.EmailSendRecords.AddAsync(record, cancellationToken);

    public Task<EmailSendRecord?> FindByIdempotencyKeyAsync(
        Guid storeId,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        _db.EmailSendRecords.FirstOrDefaultAsync(
            r => r.StoreId == storeId && r.IdempotencyKey == idempotencyKey,
            cancellationToken);

    public Task<EmailSendRecord?> FindLatestForKeyPrefixAsync(
        Guid storeId,
        string keyPrefix,
        CancellationToken cancellationToken = default)
    {
        var retryPrefix = keyPrefix + ":retry-";
        return _db.EmailSendRecords
            .Where(r => r.StoreId == storeId
                && (r.IdempotencyKey == keyPrefix || r.IdempotencyKey.StartsWith(retryPrefix)))
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<EmailSendRecord?> FindEarliestForKeyPrefixAsync(
        Guid storeId,
        string keyPrefix,
        CancellationToken cancellationToken = default)
    {
        var retryPrefix = keyPrefix + ":retry-";
        return _db.EmailSendRecords
            .Where(r => r.StoreId == storeId
                && (r.IdempotencyKey == keyPrefix || r.IdempotencyKey.StartsWith(retryPrefix)))
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailSendRecord>> ListStaleUnknownWithOperationIdAsync(
        string messageType,
        DateTime olderThanUtc,
        int take,
        CancellationToken cancellationToken = default)
    {
        var olderThan = DateTime.SpecifyKind(olderThanUtc, DateTimeKind.Utc);
        return await _db.EmailSendRecords
            .Where(r => r.MessageType == messageType
                && r.Status == EmailSendRecord.StatusUnknown
                && r.ProviderMessageId != null
                && r.CreatedAt < olderThan)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailSendRecord>> ListUnknownForReconcileAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default)
    {
        var since = DateTime.SpecifyKind(notBeforeUtc, DateTimeKind.Utc);
        return await _db.EmailSendRecords
            .Where(r => r.MessageType == messageType
                && r.Status == EmailSendRecord.StatusUnknown
                && r.ProviderMessageId != null
                && r.CreatedAt >= since)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailSendRecord>> ListFailedForRetryAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default)
    {
        // Reviewer M1: do not filter on the newest row's CreatedAt (that never ages out under H8
        // retry keys). Over-fetch Failed rows, drop no-email, keep newest per base key; the
        // delivery path anchors the 24h window + attempt cap to the first attempt.
        // notBeforeUtc reserved for callers; exhaustion is marked terminal (retries-exhausted)
        // on the delivery path so exhausted keys drop out of this list (QA Low / Security P3).
        _ = notBeforeUtc;
        var rows = await _db.EmailSendRecords
            .Where(r => r.MessageType == messageType
                && r.Status == EmailSendRecord.StatusFailed
                && (r.ErrorCode == null
                    || (r.ErrorCode != "no-email" && r.ErrorCode != "retries-exhausted")))
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(Math.Max(take * 10, take))
            .ToListAsync(cancellationToken);

        var newestPerBase = new List<EmailSendRecord>(take);
        // Security P3: dedupe by (StoreId, baseKey), not base key alone.
        var seen = new HashSet<(Guid StoreId, string Base)>();
        foreach (var row in rows)
        {
            var bas = BaseKey(row.IdempotencyKey);
            if (!seen.Add((row.StoreId, bas)))
                continue;
            newestPerBase.Add(row);
            if (newestPerBase.Count >= take)
                break;
        }

        return newestPerBase;
    }

    private static string BaseKey(string idempotencyKey)
    {
        const string marker = ":retry-";
        var idx = idempotencyKey.LastIndexOf(marker, StringComparison.Ordinal);
        return idx < 0 ? idempotencyKey : idempotencyKey[..idx];
    }

    public async Task<IReadOnlyList<EmailSendRecord>> ListUnknownWithoutOperationIdAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default)
    {
        var since = DateTime.SpecifyKind(notBeforeUtc, DateTimeKind.Utc);
        return await _db.EmailSendRecords
            .Where(r => r.MessageType == messageType
                && r.Status == EmailSendRecord.StatusUnknown
                && r.ProviderMessageId == null
                && r.CreatedAt >= since)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }
}
