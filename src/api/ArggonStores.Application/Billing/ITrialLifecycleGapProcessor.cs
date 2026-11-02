namespace ArggonStores.Application.Billing;

/// <summary>#973 Slice 4: apply end-of-trial / PastDue gap clocks for one store.</summary>
public interface ITrialLifecycleGapProcessor
{
    /// <summary>
    /// Idempotent. Applies every due transition (catch-up) and emits reminder stubs.
    /// Call under <c>RunAs(storeId)</c>. No-op when <see cref="BillingOptions.SubscriptionsEnabled"/> is false.
    /// </summary>
    Task ProcessStoreAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
