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
}
