using ArggonStores.Shared.Customers;

namespace ArggonStores.Web.Services;

/// <summary>
/// Customer attached to the sale being rung up in the POS. <c>null</c> means
/// "Consumidor Final" (the default, zero clicks). Reset after every completed sale.
/// </summary>
public interface IPosCustomerState
{
    StoreCustomerLookupDto? Selected { get; }
    event Action? OnChange;
    void Select(StoreCustomerLookupDto? customer);
    void Reset();
}

public sealed class PosCustomerState : IPosCustomerState
{
    public StoreCustomerLookupDto? Selected { get; private set; }
    public event Action? OnChange;

    public void Select(StoreCustomerLookupDto? customer)
    {
        Selected = customer;
        OnChange?.Invoke();
    }

    public void Reset() => Select(null);
}
