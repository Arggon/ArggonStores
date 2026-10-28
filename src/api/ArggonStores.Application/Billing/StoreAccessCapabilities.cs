namespace ArggonStores.Application.Billing;

/// <summary>Capability flags resolved from Status + AccessMode (design-972 §4.1).</summary>
public sealed record StoreAccessCapabilities(
    bool CanBrowseStorefront,
    bool CanMutateCatalog,
    bool CanCreatePosSale,
    bool CanUseBilling,
    bool CanUseSupport,
    bool CanExport,
    bool CanStaffCashierLogin)
{
    public bool CanMutate => CanMutateCatalog || CanCreatePosSale || CanStaffCashierLogin;

    public static StoreAccessCapabilities Full() => new(
        CanBrowseStorefront: true,
        CanMutateCatalog: true,
        CanCreatePosSale: true,
        CanUseBilling: true,
        CanUseSupport: true,
        CanExport: true,
        CanStaffCashierLogin: true);

    public static StoreAccessCapabilities BillingSupportExportOnly() => new(
        CanBrowseStorefront: false,
        CanMutateCatalog: false,
        CanCreatePosSale: false,
        CanUseBilling: true,
        CanUseSupport: true,
        CanExport: true,
        CanStaffCashierLogin: false);

    public static StoreAccessCapabilities ReadOnlyCaps() => new(
        CanBrowseStorefront: true,
        CanMutateCatalog: false,
        CanCreatePosSale: false,
        CanUseBilling: true,
        CanUseSupport: true,
        CanExport: true,
        CanStaffCashierLogin: false);
}
