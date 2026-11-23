using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IEmailSendRecordRepository
{
    Task AddAsync(EmailSendRecord record, CancellationToken cancellationToken = default);

    Task<EmailSendRecord?> FindByIdempotencyKeyAsync(
        Guid storeId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);





    Task<EmailSendRecord?> FindLatestForKeyPrefixAsync(
        Guid storeId,
        string keyPrefix,
        CancellationToken cancellationToken = default);




    Task<EmailSendRecord?> FindEarliestForKeyPrefixAsync(
        Guid storeId,
        string keyPrefix,
        CancellationToken cancellationToken = default);






    Task<IReadOnlyList<EmailSendRecord>> ListStaleUnknownWithOperationIdAsync(
        string messageType,
        DateTime olderThanUtc,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);





    Task<IReadOnlyList<EmailSendRecord>> ListUnknownForReconcileAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);







    Task<IReadOnlyList<EmailSendRecord>> ListFailedForRetryAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);


    Task<IReadOnlyList<EmailSendRecord>> ListUnknownWithoutOperationIdAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);
}
