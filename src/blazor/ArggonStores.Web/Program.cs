using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Web;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseUrl = builder.Configuration.GetValue<string>("ApiBaseUrl")
    ?? Environment.GetEnvironmentVariable("services__api__http__0")
    ?? builder.HostEnvironment.BaseAddress;

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip
};
builder.Services.AddSingleton(jsonOptions);

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });
builder.Services.AddScoped<IBroadcastChannelService, BroadcastChannelService>();
builder.Services.AddScoped<IAuthState, AuthState>();
builder.Services.AddScoped<IApiClient, ApiClient>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IQueryCacheService, QueryCacheService>();
builder.Services.AddScoped<ICartState, CartState>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ISaleService, SaleService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IStorefrontService, StorefrontService>();
builder.Services.AddScoped<IStoreService, StoreService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IPaymentPreferenceService, PaymentPreferenceService>();
builder.Services.AddScoped<IBarcodeScanService, BarcodeScanService>();
builder.Services.AddScoped<IKeyboardShortcutService, KeyboardShortcutService>();
builder.Services.AddScoped<IReceiptPrintService, ReceiptPrintService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IPendingOrdersPoller, PendingOrdersPoller>();

var host = builder.Build();

var authState = host.Services.GetRequiredService<IAuthState>();
await authState.InitializeAsync();

var cartState = host.Services.GetRequiredService<ICartState>();
await cartState.InitializeAsync();

await host.RunAsync();
