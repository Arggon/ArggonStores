using ArggonStores.Shared.Customers;

namespace ArggonStores.Web.Services;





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
