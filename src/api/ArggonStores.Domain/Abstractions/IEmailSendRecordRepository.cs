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
    /// Latest send whose key equals <paramref name="keyPrefix"/> or starts with
    /// <c>{keyPrefix}:retry-</c> (Architect H8 retry attempts).
    /// </summary>
    Task<EmailSendRecord?> FindLatestForKeyPrefixAsync(
        Guid storeId,
        string keyPrefix,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Earliest send for the base key or any <c>:retry-n</c> (anchors Reviewer M1 retry window).
    /// </summary>
    Task<EmailSendRecord?> FindEarliestForKeyPrefixAsync(
        Guid storeId,
        string keyPrefix,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Unknown sends with a provider operation id in <c>[notBeforeUtc, olderThanUtc)</c>
    /// (Security P3 / Reviewer L-b: bound the stale-Unknown alert window so the same rows
    /// are not re-alerted forever — e.g. [now−48h, now−24h)).
    /// </summary>
    Task<IReadOnlyList<EmailSendRecord>> ListStaleUnknownWithOperationIdAsync(
        string messageType,
        DateTime olderThanUtc,
        DateTime notBeforeUtc,
        int take,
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
    /// Newest Failed send per base idempotency key, excluding <c>no-email</c> (Reviewer M1).
    /// The DISTINCT scan is bounded to rows created at/after <paramref name="notBeforeUtc"/> (the
    /// retry window); the exact window/cap is still enforced in <c>EmailConstanciaDelivery</c>
    /// against the first attempt.
    /// </summary>
    Task<IReadOnlyList<EmailSendRecord>> ListFailedForRetryAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Unknown sends with no provider operation id (start-failed) in the retry window.</summary>
    Task<IReadOnlyList<EmailSendRecord>> ListUnknownWithoutOperationIdAsync(
        string messageType,
        DateTime notBeforeUtc,
        int take,
        CancellationToken cancellationToken = default);
}
