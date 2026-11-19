namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// Soft projection input: sum of current plan AmountArs for paying stores (no trials).
/// Label any alert as <b>projection</b>, never ingresos brutos (Finance #974 §3.5).
/// </summary>
public interface IMonotributoPayingMrrQuery
{
    Task<decimal> SumPayingMrrArsAsync(CancellationToken cancellationToken = default);
}
