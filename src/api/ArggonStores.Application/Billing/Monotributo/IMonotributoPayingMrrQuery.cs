namespace ArggonStores.Application.Billing.Monotributo;





public interface IMonotributoPayingMrrQuery
{
    Task<decimal> SumPayingMrrArsAsync(CancellationToken cancellationToken = default);
}
