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
        // QA MEDIUM / Reviewer L-1: pick newest row per (StoreId, baseKey) in SQL first, then
        // drop bases whose newest is retries-exhausted, then LIMIT. Otherwise older Failed
        // rows of exhausted keys fill the take budget and starve live retries.
        // notBeforeUtc reserved for callers (window/cap enforced on the delivery path).
        _ = notBeforeUtc;
        if (take <= 0)
            return Array.Empty<EmailSendRecord>();

        const string noEmail = "no-email";
        const string retriesExhausted = "retries-exhausted";
        // regexp_replace strips trailing :retry-n so base keys match AcuseEmailTemplates.BaseKey.
        return await _db.EmailSendRecords
            .FromSqlInterpolated($"""
                SELECT e."Id", e."StoreId", e."IdempotencyKey", e."MessageType", e."MaskedTo",
                       e."Status", e."ProviderMessageId", e."ErrorCode", e."CreatedAt", e."UpdatedAt"
                FROM (
                    SELECT DISTINCT ON ("StoreId", regexp_replace("IdempotencyKey", ':retry-[0-9]+$', ''))
                           "Id", "StoreId", "IdempotencyKey", "MessageType", "MaskedTo",
                           "Status", "ProviderMessageId", "ErrorCode", "CreatedAt", "UpdatedAt"
                    FROM "EmailSendRecords"
                    WHERE "MessageType" = {messageType}
                      AND "Status" = {EmailSendRecord.StatusFailed}
                      AND ("ErrorCode" IS NULL OR "ErrorCode" <> {noEmail})
                    ORDER BY "StoreId",
                             regexp_replace("IdempotencyKey", ':retry-[0-9]+$', ''),
                             "CreatedAt" DESC,
                             "Id" DESC
                ) e
                WHERE e."ErrorCode" IS DISTINCT FROM {retriesExhausted}
                ORDER BY e."CreatedAt" DESC, e."Id" DESC
                LIMIT {take}
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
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
