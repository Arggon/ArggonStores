namespace ArggonStores.Application.Billing.Monotributo;

public interface IMonotributoTripwireTracker
{
    /// <summary>
    /// Evaluates trailing + optional projection thresholds and writes at most one audit row
    /// per (ART day, cap kind, level). Returns how many new audit rows were written.
    /// </summary>
    Task<int> SweepAsync(CancellationToken cancellationToken = default);
}
