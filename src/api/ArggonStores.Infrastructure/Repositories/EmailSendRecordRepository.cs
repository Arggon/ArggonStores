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
        var since = DateTime.SpecifyKind(notBeforeUtc, DateTimeKind.Utc);
        return await _db.EmailSendRecords
            .Where(r => r.MessageType == messageType
                && r.Status == EmailSendRecord.StatusFailed
                && r.CreatedAt >= since)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(take)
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
