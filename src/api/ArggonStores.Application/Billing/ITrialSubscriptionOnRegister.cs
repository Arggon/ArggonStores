namespace ArggonStores.Application.Billing;

/// <summary>
/// Creates a Trial <c>StoreSubscription</c> in the same registration unit of work when
/// <c>Billing:SubscriptionsEnabled</c> is true. No-op when the flag is off.
/// </summary>
public interface ITrialSubscriptionOnRegister
{
    Task EnsureTrialAsync(Guid storeId, DateTime utcNow, CancellationToken cancellationToken = default);
}
