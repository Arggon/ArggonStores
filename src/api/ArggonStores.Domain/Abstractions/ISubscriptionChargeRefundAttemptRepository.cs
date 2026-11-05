using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionChargeRefundAttemptRepository
{
    Task AddAsync(SubscriptionChargeRefundAttempt attempt, CancellationToken cancellationToken = default);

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

    /// <summary>Attempts still unsettled past <paramref name="deadlineUtc"/> (Pending/Requested/Unknown).</summary>
    Task<IReadOnlyList<SubscriptionChargeRefundAttempt>> ListOverdueAsync(
        DateTime deadlineUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);
}
