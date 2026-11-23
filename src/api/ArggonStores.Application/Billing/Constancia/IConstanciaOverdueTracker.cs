namespace ArggonStores.Application.Billing.Constancia;





public interface IConstanciaOverdueTracker
{

    Task<int> SweepAsync(CancellationToken cancellationToken = default);
}
