using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface ISubscriptionChargeRefundAttemptRepository
{
    Task AddAsync(SubscriptionChargeRefundAttempt attempt, CancellationToken cancellationToken = default);





    Task<SubscriptionChargeRefundAttempt> AddOrGetByIdempotencyKeyAsync(
        SubscriptionChargeRefundAttempt attempt, CancellationToken cancellationToken = default);

    Task<SubscriptionChargeRefundAttempt?> FindByChargeIdAsync(
        Guid subscriptionChargeId,
        CancellationToken cancellationToken = default);

    Task<SubscriptionChargeRefundAttempt?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default);





    Task<IReadOnlyList<SubscriptionCharge>> ListRefundPendingChargesAsync(
        Guid? afterChargeId,
        int take,
        CancellationToken cancellationToken = default);





    Task<IReadOnlyList<SubscriptionChargeRefundAttempt>> ListOverdueAsync(
        DateTime deadlineUtc,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken = default);





    Task<bool> HasOtherRefundPendingAsync(
        Guid storeSubscriptionId,
        Guid excludeChargeId,
        CancellationToken cancellationToken = default);
}
