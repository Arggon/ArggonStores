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
    }
    catch (JsonException)
    {
    }
}

var apiBaseUrl = builder.Configuration.GetValue<string>("ApiBaseUrl")
    ?? Environment.GetEnvironmentVariable("services__api__http__0")
    ?? builder.HostEnvironment.BaseAddress;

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

    if (features.RootElement.TryGetProperty("marketplaceEnabled", out var marketplaceEnabledElement)
        && marketplaceEnabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Features:Marketplace:Enabled"] = marketplaceEnabledElement.GetBoolean() ? "true" : "false"
        });
    }

    if (features.RootElement.TryGetProperty("storefrontEnabled", out var storefrontEnabledElement)
        && storefrontEnabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Features:Storefront:Enabled"] = storefrontEnabledElement.GetBoolean() ? "true" : "false"
        });
    }

    if (features.RootElement.TryGetProperty("deploymentMode", out var deploymentModeElement)
        && deploymentModeElement.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(deploymentModeElement.GetString()))
    {
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Deployment:Mode"] = deploymentModeElement.GetString()
        });
    }

    if (features.RootElement.TryGetProperty("internationalTransferConsent", out var consentElement)
        && consentElement.ValueKind == JsonValueKind.Object)
    {
        var consent = new Dictionary<string, string?>();
        if (consentElement.TryGetProperty("enabled", out var consentEnabledElement)
            && consentEnabledElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            consent["Features:InternationalTransferConsent:Enabled"] = consentEnabledElement.GetBoolean() ? "true" : "false";
        }

        foreach (var (property, key) in new[]
                 {
                     ("provider", "Provider"),
                     ("country", "Country"),
                     ("textVersion", "TextVersion"),
                     ("text", "Text")
                 })
        {
            if (consentElement.TryGetProperty(property, out var value)
                && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()))
            {
                consent[$"Features:InternationalTransferConsent:{key}"] = value.GetString();
            }
        }

        builder.Configuration.AddInMemoryCollection(consent);
    }
}
catch (HttpRequestException)
{
}
catch (JsonException)
{
}

var ordersHubUrl = $"{apiBaseUrl.TrimEnd('/')}/hubs/orders";

var jsonOptions = ClientJsonSerializerOptions.Default;
builder.Services.AddSingleton(jsonOptions);

builder.Services.AddSingleton(_ => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });
builder.Services.AddSingleton<ICrossTabLockService, WebLocksService>();
builder.Services.AddSingleton<ITokenManager, TokenManager>();
builder.Services.AddSingleton<IBroadcastChannelService, BroadcastChannelService>();
builder.Services.AddSingleton<LocalStorage>();
builder.Services.AddSingleton<ISessionHint, SessionHint>();
builder.Services.AddSingleton<IAuthState, AuthState>();
builder.Services.AddSingleton<ProactiveTokenRefresher>();
builder.Services.AddScoped<IApiClient, ApiClient>();
builder.Services.AddScoped<IStoreAccessState, StoreAccessState>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IFeatureFlags, FeatureFlags>();
builder.Services.AddSingleton<IInternationalTransferConsent, InternationalTransferConsent>();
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
builder.Services.AddScoped<ICustomerSessionState, CustomerSessionState>();
builder.Services.AddScoped<IAddressService, AddressService>();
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
builder.Services.AddScoped<IFederationClient, FederationClient>();
builder.Services.AddScoped<IDateTimeZoneService, DateTimeZoneService>();
builder.Services.AddScoped<IReceiptPrintService, ReceiptPrintService>();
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

host.Services.GetRequiredService<ProactiveTokenRefresher>();

var authState = host.Services.GetRequiredService<IAuthState>();
await authState.InitializeAsync();

var cartState = host.Services.GetRequiredService<ICartState>();
await cartState.InitializeAsync();

await host.RunAsync();
