// Centralized application route definitions for programmatic navigation (NavigationManager.NavigateTo).
// Do NOT use these constants in @page route templates, <a href> markup attributes or API endpoint paths.
//
// Values intentionally have NO leading slash: NavigateTo resolves relative URIs against the app's
// base URI, which keeps navigation correct regardless of the base path the app is served from.
//
// Members and their consumers:
// - Login: PosLayout.razor, ManagerLayout.razor, ApiClient.cs, AuthState.cs,
//          RoleProtectedRoute.razor.cs, RedirectToLogin.razor
// - Home:  Login.razor (after login), ManagerLayout.razor, MarketplaceRouteGuard.razor
// - MarketplaceStores + MarketplaceStoresSearch: Pages/Marketplace/Homepage.razor
// - MarketplaceStoreDetail: Pages/Storefront.razor.cs, Pages/Marketplace/CreateStore.razor

namespace ArggonStores.Web.Services;

public static class AppRoutes
{
    /// <summary>Login page.</summary>
    public const string Login = "login";

    /// <summary>POS home page.</summary>
    public const string Home = "./";

    /// <summary>Cash reconciliation page.</summary>
    public const string CashReconciliation = "inventory/cash-reconciliation";

    /// <summary>Marketplace stores listing page.</summary>
    public const string MarketplaceStores = "marketplace/stores";

    /// <summary>Marketplace stores listing filtered by a search query.</summary>
    public static string MarketplaceStoresSearch(string searchQuery) =>
        $"{MarketplaceStores}?search={Uri.EscapeDataString(searchQuery)}";

    /// <summary>Individual marketplace store page.</summary>
    public static string MarketplaceStoreDetail(string subdomain) =>
        $"{MarketplaceStores}/{subdomain}";
}
