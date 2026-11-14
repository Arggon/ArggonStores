using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Web;
using ArggonStores.Web.Serialization;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// CreateDefault loads appsettings files asynchronously; the first read of
// builder.Configuration would race the fetch and miss ApiBaseUrl on static
// hosts (SWA, nginx...). Load them explicitly so ApiBaseUrl resolves before
// the first API call. Production value lives in appsettings.Production.json.
// The stream must be fully buffered: AddJsonStream reads synchronously, which
// the browser HTTP stream does not support.
var bootstrapHttpClient = new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) };
await LoadConfigurationFileAsync(builder, bootstrapHttpClient, "appsettings.json");
await LoadConfigurationFileAsync(builder, bootstrapHttpClient, $"appsettings.{builder.HostEnvironment.Environment}.json");

static async Task LoadConfigurationFileAsync(WebAssemblyHostBuilder builder, HttpClient httpClient, string path)
{
    try
    {
        var bytes = await httpClient.GetByteArrayAsync(path);
        using var stream = new MemoryStream(bytes);
        builder.Configuration.AddJsonStream(stream);
    }
    catch (HttpRequestException)
    {
        // Optional file: fall back to the environment-variable chain below.
    }
    catch (JsonException)
    {
        // Static hosts may serve a navigation-fallback page (200 + HTML) for
        // a missing file instead of 404; never fail boot over that.
    }
}

var apiBaseUrl = builder.Configuration.GetValue<string>("ApiBaseUrl")
    ?? Environment.GetEnvironmentVariable("services__api__http__0")
    ?? builder.HostEnvironment.BaseAddress;

// Feature flags (bug-taxes-flag-wasm-blind): the browser has no environment
// variables, so the AppHost's Features__Taxes__Enabled never reaches WASM and
// the wwwroot default (true) would drift from the value the API actually
// computes with. The API serves the effective flags from
// GET /api/config/features; fetch it here and layer it into configuration
// AFTER the JSON files above — later sources win, so the API truth overrides
// wwwroot. Any failure (API down, HTTP error, bad payload) keeps the appsettings
// fallback in place and must NEVER break boot.
try
{
    var featuresBytes = await bootstrapHttpClient.GetByteArrayAsync($"{apiBaseUrl.TrimEnd('/')}/api/config/features");
    using var features = JsonDocument.Parse(featuresBytes);
    if (features.RootElement.TryGetProperty("taxesEnabled", out var taxesEnabledElement)
        && taxesEnabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Features:Taxes:Enabled"] = taxesEnabledElement.GetBoolean() ? "true" : "false"
        });
    }

    if (features.RootElement.TryGetProperty("withdrawalRequestsEnabled", out var withdrawalEnabledElement)
        && withdrawalEnabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Features:WithdrawalRequests:Enabled"] = withdrawalEnabledElement.GetBoolean() ? "true" : "false"
        });
    }
}
catch (HttpRequestException)
{
    // API unreachable: keep the wwwroot fallback (default true).
}
catch (JsonException)
{
    // Malformed payload (or a navigation-fallback HTML page): keep the wwwroot
    // fallback (default true).
}

// Feeds the SignalR adapter registration in task 4.4.
var ordersHubUrl = $"{apiBaseUrl.TrimEnd('/')}/hubs/orders";

var jsonOptions = ClientJsonSerializerOptions.Default;
builder.Services.AddSingleton(jsonOptions);

// Raw (unauthenticated) HttpClient for TokenManager's refresh and logout-revoke
// calls — never goes through ApiClient (circular dependency) and carries no auth
// handler.
builder.Services.AddSingleton(_ => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });
// Singleton: the cross-tab Web Locks mutex TokenManager holds around renewals —
// two tabs refreshing in the same instant must not race on the persisted head
// (task-cross-tab-refresh-simultaneous-race). One JS module import per app
// lifetime, like LocalStorage.
builder.Services.AddSingleton<ICrossTabLockService, WebLocksService>();
builder.Services.AddSingleton<ITokenManager, TokenManager>();
// Singleton: AuthState (singleton) consumes it, and WASM has one app-wide
// scope — the BroadcastChannel is inherently app-global.
builder.Services.AddSingleton<IBroadcastChannelService, BroadcastChannelService>();
// Singleton (not scoped): TokenManager is a singleton that resolves IAuthState
// from the root provider, and Blazor WASM forbids resolving scoped services
// directly from the root (DirectScopedResolvedFromRootException). WASM runs a
// single app-wide scope, so the singleton lifetime is equivalent.
builder.Services.AddSingleton<LocalStorage>();
// Singleton: the session hint is a read-only cookie probe consumed by the (scoped)
// customer session; one JS module import per app lifetime, like LocalStorage.
builder.Services.AddSingleton<ISessionHint, SessionHint>();
builder.Services.AddSingleton<IAuthState, AuthState>();
// Singleton: app-lifetime bridge from AuthState's proactive renewal signals
// (75%-lifetime refresh timer, cross-tab "logged-in" relay) to the single-flight
// TokenManager — the subscription that keeps OnRefreshNeeded from being dead code.
builder.Services.AddSingleton<ProactiveTokenRefresher>();
builder.Services.AddScoped<IApiClient, ApiClient>();
builder.Services.AddScoped<IStoreAccessState, StoreAccessState>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IFeatureFlags, FeatureFlags>();
// Singleton: consumed by singleton AuthState (see note above).
builder.Services.AddSingleton<IQueryCacheService, QueryCacheService>();
builder.Services.AddScoped<IStockVersionService, StockVersionService>();
builder.Services.AddScoped<StoreCacheService>();
builder.Services.AddScoped<IStoreCrudService, StoreCrudService>();
builder.Services.AddScoped<IStoreProductClientService, StoreProductClientService>();
builder.Services.AddScoped<IStoreInventoryClientService, StoreInventoryClientService>();
builder.Services.AddScoped<IStorePricingClientService, StorePricingClientService>();
builder.Services.AddScoped<IMarketplaceClientService, MarketplaceClientService>();
builder.Services.AddScoped<ISubscriptionBillingClient, SubscriptionBillingClient>();
builder.Services.AddScoped<IReceptorBillingClient, ReceptorBillingClient>();
builder.Services.AddScoped<IReceptorBillingState, ReceptorBillingState>();
builder.Services.AddScoped<ICartState, PosCartState>();
builder.Services.AddScoped<IPosQuickAddService, PosQuickAddService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ISaleService, SaleService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IStorefrontService, StorefrontService>();
builder.Services.AddScoped<ArggonStores.Web.Services.Abstractions.IWithdrawalClient, ArggonStores.Web.Services.WithdrawalClient>();
builder.Services.AddScoped<IStorefrontCartState, StorefrontCartState>();
// Customer (shopper) session + address book (openspec add-customer-checkout-profile,
// tasks 2.1/2.3). The raw HttpClient singleton (no auth handler) is shared with
// TokenManager: CustomerSessionState/AddressService build their own requests because
// they must include browser credentials (session/antiforgery cookies) and the customer
// bearer token, which the POS-oriented ApiClient does not manage.
builder.Services.AddScoped<ICustomerSessionState, CustomerSessionState>();
builder.Services.AddScoped<IAddressService, AddressService>();
// Accounts-host pages (openspec add-customer-checkout-profile, group 3): profile,
// password change, sign-in and order history share the raw HttpClient with
// CustomerSessionState/AddressService for the same credentials reasons.
builder.Services.AddScoped<ICustomerAccountClient, CustomerAccountClient>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IMerchantDataExportClient, MerchantDataExportClient>();
builder.Services.AddScoped<IStoreCustomerService, StoreCustomerService>();
builder.Services.AddScoped<IPaymentPreferenceService, PaymentPreferenceService>();
builder.Services.AddScoped<IBarcodeScanService, BarcodeScanService>();
builder.Services.AddScoped<IKeyboardShortcutService, KeyboardShortcutService>();
builder.Services.AddScoped<ICashShiftService, CashShiftService>();
builder.Services.AddScoped<IPosCustomerState, PosCustomerState>();

builder.Services.AddScoped<ICheckoutFacade, CheckoutFacade>();
builder.Services.AddScoped<IShiftActionService, ShiftActionService>();
builder.Services.AddScoped<IStoreSettingsService, StoreSettingsService>();
builder.Services.AddScoped<IDateTimeZoneService, DateTimeZoneService>();
builder.Services.AddScoped<IReceiptPrintService, ReceiptPrintService>();
// Singleton: app-global toast state (OpenSpec add-storefront-cart-add-feedback-
// and-sync-status); the storefront toast host subscribes to its OnChange event.
builder.Services.AddSingleton<IToastService, ToastService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IOrdersHubClient, OrdersHubClient>();
builder.Services.AddScoped<IPendingOrdersPoller>(sp =>
    new PendingOrdersHubAdapter(
        sp.GetRequiredService<IOrdersHubClient>(),
        sp.GetRequiredService<IApiClient>(),
        sp.GetRequiredService<IAuthState>(),
        ordersHubUrl,
        sp.GetRequiredService<ILogger<PendingOrdersHubAdapter>>()));

var host = builder.Build();

// Resolve the proactive-renewal bridge before the boot restore can schedule its
// first timer: the refresher subscribes to IAuthState.OnRefreshNeeded in its
// constructor and must be alive for the app's whole lifetime.
host.Services.GetRequiredService<ProactiveTokenRefresher>();

var authState = host.Services.GetRequiredService<IAuthState>();
await authState.InitializeAsync();

var cartState = host.Services.GetRequiredService<ICartState>();
await cartState.InitializeAsync();

await host.RunAsync();
