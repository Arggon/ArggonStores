// Centralized application route definitions for programmatic navigation (NavigationManager.NavigateTo).
// Do NOT use these constants in @page route templates, <a href> markup attributes or API endpoint paths.
//
// Values intentionally have NO leading slash: NavigateTo resolves relative URIs against the app's
// base URI, which keeps navigation correct regardless of the base path the app is served from.
//
// Members and their consumers:
// - Login: PosLayout.razor, ManagerLayout.razor, ApiClient.cs, AuthState.cs,
//          RoleProtectedRoute.razor.cs, RedirectToLogin.razor, Pages/Account/AccountLogin.razor
// - Home:  Login.razor (after staff login), ManagerLayout.razor, MarketplaceRouteGuard.razor
// - Marketplace: Login.razor (after customer login)
// - MarketplaceStores + MarketplaceStoresSearch: Pages/Marketplace/Homepage.razor
// - MarketplaceStore: Pages/Storefront.razor.cs, Pages/Marketplace/CreateStore.razor

namespace ArggonStores.Web.Services;

public static class AppRoutes
{
    /// <summary>Login page.</summary>
    public const string Login = "login";

    /// <summary>
    /// POS home page (the Checkout screen). Moved from the app root to <c>/pos</c>
    /// (task-root-opens-marketplace): the root now opens the marketplace.
    /// </summary>
    public const string Home = "pos";

    /// <summary>Marketplace home page (consumers: Login.razor post-customer-signin target).</summary>
    public const string Marketplace = "marketplace";

    /// <summary>Public subscription bands page (#975).</summary>
    public const string MarketplacePlanes = "marketplace/planes";

    /// <summary>Manager subscription / rights surface (#975 / #745). Also POS deny redirect (#973 S2a).</summary>
    public const string InventorySubscription = "inventory/subscription";

    /// <summary>Cash reconciliation page.</summary>
    public const string CashReconciliation = "inventory/cash-reconciliation";

    /// <summary>Marketplace stores listing page.</summary>
    public const string MarketplaceStores = "marketplace/stores";

    /// <summary>Marketplace stores listing filtered by a search query.</summary>
    public static string MarketplaceStoresSearch(string searchQuery) =>
        $"{MarketplaceStores}?search={Uri.EscapeDataString(searchQuery)}";

    /// <summary>Individual marketplace store page (the Storefront route; NOT StoreDetail's /detail suffix).</summary>
    public static string MarketplaceStore(string subdomain) =>
        $"{MarketplaceStores}/{subdomain}";

    /// <summary>Customer registration page (issue #57). Consumers: Pages/Account/AccountRegister.razor route, CustomerAuthGate sign-in panel.</summary>
    public const string AccountRegister = "account/register";

    /// <summary>"My profile" page (customer/shopper accounts, tasks 3.1/3.2).</summary>
    public const string AccountProfile = "account/profile";

    /// <summary>"My orders" page (customer/shopper accounts, task 3.3).</summary>
    public const string AccountOrders = "account/orders";

    /// <summary>"My order" detail page (spec-customer-order-detail-pay-145). Consumers: Pages/Account/MyOrders.razor rows, MyOrderDetail.razor back link.</summary>
    public static string AccountOrderDetail(Guid orderId) => $"{AccountOrders}/{orderId}";
}
