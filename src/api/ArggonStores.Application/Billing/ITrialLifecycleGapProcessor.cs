namespace ArggonStores.Application.Billing;


public interface ITrialLifecycleGapProcessor
{




    Task ProcessStoreAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
