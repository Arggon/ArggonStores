namespace ArggonStores.Application.Billing.Monotributo;

public interface IMonotributoTripwireTracker
{




    Task<int> SweepAsync(CancellationToken cancellationToken = default);
}
