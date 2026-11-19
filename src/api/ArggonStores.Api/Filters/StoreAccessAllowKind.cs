namespace ArggonStores.Api.Filters;

/// <summary>Allowlist kinds for <see cref="StoreAccessAllowAttribute"/> (#973 Slice 2).</summary>
public enum StoreAccessAllowKind
{
    CatalogRead = 0,
    CatalogMutate = 1,
    PosSale = 2,
    CashierLogin = 3,
    Billing = 4,
    Support = 5,
    Export = 6,
    StoreMetaRead = 7,
}
