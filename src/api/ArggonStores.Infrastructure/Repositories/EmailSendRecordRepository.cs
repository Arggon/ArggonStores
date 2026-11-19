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
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default)
    {
        var olderThan = DateTime.SpecifyKind(olderThanUtc, DateTimeKind.Utc);
        var notBefore = DateTime.SpecifyKind(notBeforeUtc, DateTimeKind.Utc);
        return await _db.EmailSendRecords
            .Where(r => r.MessageType == messageType
                && r.Status == EmailSendRecord.StatusUnknown
                && r.ProviderMessageId != null
                && r.CreatedAt >= notBefore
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
        // QA MEDIUM r5/r6 / Reviewer L-1: DISTINCT ON newest per (StoreId, baseKey) across ALL
        // statuses, then keep only bases whose newest row is Failed and not terminal
        // (retries-exhausted / no-email), then LIMIT. Scoping DISTINCT to Failed alone left
        // recovered (Succeeded retry) and Unknown-newest bases crowding out live retries via
        // their leftover Failed first attempts.
        // #1184 blocker 8 (Data MEDIUM): bound the inner scan by the retry window. A base whose
        // newest row predates notBeforeUtc cannot be retried by the caller either (the delivery
        // path re-checks the window against the first attempt), so filtering before DISTINCT ON is
        // semantics-preserving and shrinks the DISTINCT input to the window; IX_EmailSendRecords_RetryWindow
        // (MessageType, CreatedAt DESC, Id DESC) range-seeks the window rows. The exact window/cap
        // stays enforced on the delivery path.
        var since = DateTime.SpecifyKind(notBeforeUtc, DateTimeKind.Utc);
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
                      AND "CreatedAt" >= {since}
                    ORDER BY "StoreId",
                             regexp_replace("IdempotencyKey", ':retry-[0-9]+$', ''),
                             "CreatedAt" DESC,
                             "Id" DESC
                ) e
                WHERE e."Status" = {EmailSendRecord.StatusFailed}
                  AND (e."ErrorCode" IS NULL OR e."ErrorCode" <> {noEmail})
                  AND e."ErrorCode" IS DISTINCT FROM {retriesExhausted}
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
