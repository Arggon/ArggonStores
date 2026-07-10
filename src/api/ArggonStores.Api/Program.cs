using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Api.Middleware;
using ArggonStores.Application.Abstractions;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Config;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

var builder = WebApplication.CreateBuilder(args);

// ── OpenTelemetry ──
builder.Logging.AddOpenTelemetry(options => options.AddOtlpExporter());
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddEntityFrameworkCoreInstrumentation()
        .AddOtlpExporter())
    .WithLogging(l => l.AddOtlpExporter());

builder.WebHost.ConfigureKestrel(options =>
{
    // Only hardcode port 5000 when NOT running under Aspire (Aspire manages ports via ASPNETCORE_URLS)
    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
    {
        options.ListenAnyIP(5000);
    }
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy("Dev", policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            policy.AllowAnyOrigin();
        }
        else
        {
            policy.WithOrigins("http://localhost:8080");
        }
        policy.AllowAnyHeader().AllowAnyMethod();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT Authorization header using the Bearer scheme."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("bearer", document)] = []
    });
});

builder.Services.Configure<PosSettings>(builder.Configuration.GetSection("PosSettings"));
builder.Services.AddSingleton(sp =>
{
    var posSettings = sp.GetRequiredService<IOptions<PosSettings>>().Value;
    var mercadoPagoSection = builder.Configuration.GetSection("PosSettings:MercadoPago");
    var envAccessToken = Environment.GetEnvironmentVariable("MERCADOPAGO_ACCESS_TOKEN")
        ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__AccessToken");
    var envPublicKey = Environment.GetEnvironmentVariable("MERCADOPAGO_PUBLIC_KEY")
        ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__PublicKey");
    var envWebhookSecret = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
        ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__WebhookSecret");
    var envApiBaseUrl = Environment.GetEnvironmentVariable("ARGGONSTORES_API_BASE_URL")
        ?? Environment.GetEnvironmentVariable("PosSettings__ApiBaseUrl");
    if (!string.IsNullOrWhiteSpace(envAccessToken))
        posSettings.MercadoPago.AccessToken = envAccessToken;
    if (!string.IsNullOrWhiteSpace(envPublicKey))
        posSettings.MercadoPago.PublicKey = envPublicKey;
    if (!string.IsNullOrWhiteSpace(envWebhookSecret))
        posSettings.MercadoPago.WebhookSecret = envWebhookSecret;
    if (!string.IsNullOrWhiteSpace(envApiBaseUrl))
        posSettings.ApiBaseUrl = envApiBaseUrl;
    return posSettings;
});
builder.Services.AddSingleton(_ => new PaymentClient());
builder.Services.AddScoped(_ => new PreferenceClient());

builder.Services.AddInfrastructure(
    builder.Configuration,
    registerDbContext: !builder.Environment.IsEnvironment("Testing"));

// JWT Authentication - skip in Testing environment
var jwtSecret = builder.Configuration["Jwt:Secret"];
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "ArggonStores";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ArggonStores";

if (builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = false,
                ValidateAudience = false,
                ValidateLifetime = false,
                ValidateIssuerSigningKey = false,
                SignatureValidator = (token, parameters) => new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(token)
            };
        });
}
else
{
    if (string.IsNullOrWhiteSpace(jwtSecret))
    {
        throw new InvalidOperationException("Jwt:Secret is not configured.");
    }

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtIssuer,
                ValidAudience = jwtAudience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
            };
        });
}

builder.Services.AddAuthorization();

// Application services
builder.Services.AddScoped<IAuthService, ArggonStores.Application.Services.AuthService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IStorefrontProductService, StorefrontProductService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<ISaleService, SaleService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IStoreService, StoreService>();
builder.Services.AddScoped<IStoreProductService, StoreProductService>();
builder.Services.AddScoped<IStoreInventoryService, StoreInventoryService>();
builder.Services.AddScoped<IMarketplaceSearchService, MarketplaceSearchService>();
builder.Services.AddScoped<IStoreProductPriceService, StoreProductPriceService>();

var mercadoPagoSettings = builder.Configuration.GetSection("PosSettings:MercadoPago");
var envAccessToken = Environment.GetEnvironmentVariable("MERCADOPAGO_ACCESS_TOKEN")
    ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__AccessToken");
var envPublicKey = Environment.GetEnvironmentVariable("MERCADOPAGO_PUBLIC_KEY")
    ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__PublicKey");
var envWebhookSecret = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
    ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__WebhookSecret");
var configAccessToken = mercadoPagoSettings["AccessToken"];
var configPublicKey = mercadoPagoSettings["PublicKey"];
var configWebhookSecret = mercadoPagoSettings["WebhookSecret"];

var mercadoPagoAccessToken = !string.IsNullOrWhiteSpace(envAccessToken) ? envAccessToken : configAccessToken;
var mercadoPagoPublicKey = !string.IsNullOrWhiteSpace(envPublicKey) ? envPublicKey : configPublicKey;
var mercadoPagoWebhookSecret = !string.IsNullOrWhiteSpace(envWebhookSecret) ? envWebhookSecret : configWebhookSecret;

// Validate MercadoPago configuration - fail fast in production
var isProduction = !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing");

if (!string.IsNullOrWhiteSpace(mercadoPagoAccessToken))
{
    if (isProduction && IsPlaceholderValue(mercadoPagoAccessToken))
    {
        throw new InvalidOperationException(
            "MercadoPago AccessToken has placeholder value. Set MERCADOPAGO_ACCESS_TOKEN to a valid token.");
    }
    MercadoPagoConfig.AccessToken = mercadoPagoAccessToken;
}
else if (isProduction)
{
    throw new InvalidOperationException(
        "MercadoPago AccessToken is not configured. Set MERCADOPAGO_ACCESS_TOKEN environment variable.");
}

if (isProduction)
{
    if (string.IsNullOrWhiteSpace(mercadoPagoPublicKey))
    {
        throw new InvalidOperationException(
            "MercadoPago PublicKey is not configured. Set MERCADOPAGO_PUBLIC_KEY.");
    }
    if (IsPlaceholderValue(mercadoPagoPublicKey))
    {
        throw new InvalidOperationException(
            "MercadoPago PublicKey has placeholder value. Set MERCADOPAGO_PUBLIC_KEY.");
    }

    if (string.IsNullOrWhiteSpace(mercadoPagoWebhookSecret))
    {
        throw new InvalidOperationException(
            "MercadoPago WebhookSecret is not configured. Webhook authentication will fail. Set MERCADOPAGO_WEBHOOK_SECRET.");
    }
    if (IsPlaceholderValue(mercadoPagoWebhookSecret))
    {
        throw new InvalidOperationException(
            "MercadoPago WebhookSecret has placeholder value. Set MERCADOPAGO_WEBHOOK_SECRET.");
    }
}

var configApiBaseUrl = builder.Configuration["PosSettings:ApiBaseUrl"]
    ?? builder.Configuration["ARGGONSTORES_API_BASE_URL"];
var apiBaseUrl = Environment.GetEnvironmentVariable("ARGGONSTORES_API_BASE_URL")
    ?? Environment.GetEnvironmentVariable("PosSettings__ApiBaseUrl")
    ?? configApiBaseUrl;

if (isProduction)
{
    if (string.IsNullOrWhiteSpace(apiBaseUrl))
    {
        throw new InvalidOperationException(
            "ARGGONSTORES_API_BASE_URL is not configured. Set a public HTTPS URL for webhook delivery.");
    }
    if (apiBaseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "ARGGONSTORES_API_BASE_URL contains 'localhost'. Set a public HTTPS URL for webhook delivery.");
    }
    if (!apiBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "ARGGONSTORES_API_BASE_URL must use HTTPS. Set a public HTTPS URL for webhook delivery.");
    }
}
else if (string.IsNullOrWhiteSpace(apiBaseUrl))
{
    Console.WriteLine("WARNING: ARGGONSTORES_API_BASE_URL is not configured. Webhooks will use localhost fallback.");
}
else if (apiBaseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine("WARNING: ARGGONSTORES_API_BASE_URL contains 'localhost'. MercadoPago webhooks will not be delivered.");
}

var app = builder.Build();

app.UseStaticFiles();
app.UseRouting();
app.UseCors("Dev");
app.UseMiddleware<SubdomainMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapFallbackToFile("index.html");

// Seed database on startup (skip in Testing environment)
if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();
    await dbContext.Database.MigrateAsync();
    await DataSeeder.SeedAsync(scope.ServiceProvider);
}

app.Run();

public partial class Program
{
    private static bool IsPlaceholderValue(string value)
    {
        var trimmed = value.Trim();
        return string.Equals(trimmed, "YOUR_ACCESS_TOKEN", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_ACCESS_TOKEN_HERE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_PUBLIC_KEY", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_PUBLIC_KEY_HERE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_WEBHOOK_SECRET", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_WEBHOOK_SECRET_HERE", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("TEST_TOKEN_", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("access_token=", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("xxxxxxxx");
    }
}
