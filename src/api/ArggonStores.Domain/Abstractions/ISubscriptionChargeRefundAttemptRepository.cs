using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionChargeRefundAttemptRepository
{
    Task AddAsync(SubscriptionChargeRefundAttempt attempt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Insert attempt. Returns the persisted row. On unique violation (SQLSTATE 23505),
    /// detaches the insert and reloads by <see cref="SubscriptionChargeRefundAttempt.IdempotencyKey"/>.
    /// </summary>
    Task<SubscriptionChargeRefundAttempt> AddOrGetByIdempotencyKeyAsync(
        SubscriptionChargeRefundAttempt attempt, CancellationToken cancellationToken = default);

    Task<SubscriptionChargeRefundAttempt?> FindByChargeIdAsync(
        Guid subscriptionChargeId,
        CancellationToken cancellationToken = default);

    Task<SubscriptionChargeRefundAttempt?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bounded scan of RefundPending charges that still need a refund attempt (or a retryable
    /// Failed/Unknown attempt). Keyset on charge Id; never unbounded.
    /// </summary>
    Task<IReadOnlyList<SubscriptionCharge>> ListRefundPendingChargesAsync(
        Guid? afterChargeId,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts still unsettled past <paramref name="deadlineUtc"/>
    /// (Pending/Requested/Unknown/Failed — Legal #1218: Failed must alert).
    /// </summary>
    Task<IReadOnlyList<SubscriptionChargeRefundAttempt>> ListOverdueAsync(
        DateTime deadlineUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// True when another Approved charge on the same subscription is still RefundPending
    /// (Legal #1218: decided constancia only after all targeted charges settle).
    /// </summary>
    Task<bool> HasOtherRefundPendingAsync(
        Guid storeSubscriptionId,
        Guid excludeChargeId,
        CancellationToken cancellationToken = default);
}
