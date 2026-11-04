using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IEmailSendRecordRepository
{
    Task AddAsync(EmailSendRecord record, CancellationToken cancellationToken = default);

    Task<EmailSendRecord?> FindByIdempotencyKeyAsync(
        Guid storeId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
}
