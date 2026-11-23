namespace ArggonStores.Application.Billing;





public interface ITrialSubscriptionOnRegister
{
    Task EnsureTrialAsync(Guid storeId, DateTime utcNow, CancellationToken cancellationToken = default);
}
