using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Web;
using ArggonStores.Web.Services;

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
builder.Services.AddScoped<BroadcastChannelService>();
builder.Services.AddScoped<AuthState>();
builder.Services.AddScoped<ApiClient>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<QueryCacheService>();
builder.Services.AddScoped<CartState>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<SaleService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<StorefrontService>();
builder.Services.AddScoped<StoreService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<PaymentPreferenceService>();
builder.Services.AddScoped<BarcodeScanService>();
builder.Services.AddScoped<KeyboardShortcutService>();

var host = builder.Build();

var authState = host.Services.GetRequiredService<AuthState>();
await authState.InitializeAsync();

var cartState = host.Services.GetRequiredService<CartState>();
await cartState.InitializeAsync();

await host.RunAsync();
