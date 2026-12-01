
namespace ArggonStores.Web.Services;

public static class AppRoutes
{
    public const string Login = "login";

    public const string Home = "pos";

    public const string Marketplace = "marketplace";

    public const string MarketplacePlanes = "marketplace/planes";

    public const string InventorySubscription = "inventory/subscription";

    public const string CashReconciliation = "inventory/cash-reconciliation";

    public const string MarketplaceStores = "marketplace/stores";

    public static string MarketplaceStoresSearch(string searchQuery) =>
        $"{MarketplaceStores}?search={Uri.EscapeDataString(searchQuery)}";

    public static string MarketplaceStore(string subdomain) =>
        $"{MarketplaceStores}/{subdomain}";

    public static string Storefront(string subdomain) =>
        $"storefront/{subdomain}";

    public const string AccountRegister = "account/register";

    public const string AccountProfile = "account/profile";

    public const string AccountOrders = "account/orders";

    public static string AccountOrderDetail(Guid orderId) => $"{AccountOrders}/{orderId}";
}
