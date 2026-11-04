using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IEmailSendRecordRepository
{
    Task AddAsync(EmailSendRecord record, CancellationToken cancellationToken = default);

    Task<EmailSendRecord?> FindByIdempotencyKeyAsync(
        Guid storeId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Unknown sends with a provider operation id, created within <paramref name="notBeforeUtc"/>…now
    /// (24h reconcile window). Platform sweep uses this under RunAsPlatform.
    /// </summary>
    Task<IReadOnlyList<EmailSendRecord>> ListUnknownForReconcileAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Failed sends created within the retry window (same idempotency key on retry).
    /// </summary>
    Task<IReadOnlyList<EmailSendRecord>> ListFailedForRetryAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);
}
