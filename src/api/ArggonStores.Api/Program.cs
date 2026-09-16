using System.Net;
using System.Collections.Concurrent;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Cart;
using ArggonStores.Application.Categories;
using ArggonStores.Application.Dashboard;
using ArggonStores.Application.Inventory;
using ArggonStores.Application.Marketplace;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Products;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ArggonStores.Api.HealthChecks;
using ArggonStores.Api.Auth;
using ArggonStores.Api.Controllers;
using ArggonStores.Api.Hubs;
using ArggonStores.Api.Middleware;
using ArggonStores.Api.Observability;
using Microsoft.AspNetCore.Diagnostics;
using ArggonStores.Api.Services;
using QuestPDF.Infrastructure;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using MercadoPago.Config;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Trace;
ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddOpenTelemetry().WithTracing(tracing =>
{
    tracing.AddProcessor(new HubQueryStringRedactingProcessor());
});

builder.WebHost.ConfigureKestrel(options =>
{
    // Only hardcode port 5000 when NOT running under Aspire (Aspire manages ports via ASPNETCORE_URLS)
    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
    {
        options.ListenAnyIP(5000);
    }
});

// Shared source of truth for the public-read cache duration: the ResponseCache
// profile (Cache-Control headers) and the OutputCache policy (server-side TTL)
// must never diverge, or shared caches would expire at a different pace than
// the origin caches. Both read the value lazily (DI-resolved configuration /
// first-request policy build) so configuration overrides apply.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddOptions<MvcOptions>().Configure<IConfiguration>((options, config) =>
{
    options.CacheProfiles["PublicRead"] = new CacheProfile
    {
        Duration = config.GetValue("Caching:PublicReadSeconds", 60),
        // Emit Vary: Origin so downstream shared caches (future CDN) keep the
        // CORS echo (computed per request origin) from being replayed across
        // origins; the server-side OutputCache already varies by Origin.
        VaryByHeader = "Origin"
    };
});

builder.Services.AddSignalR();

// ── Customer session (design D3/D4/D5) ──
builder.Services.Configure<CustomerSessionCookieOptions>(
    builder.Configuration.GetSection(CustomerSessionCookieOptions.SectionName));

// Antiforgery for /api/account mutations: double-submit cookie + X-CSRF-TOKEN header
// fetched by the WASM client from GET /api/account/antiforgery/token.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AccountController.AntiforgeryHeaderName;
    options.Cookie.Name = "arggonstores.antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    // Always secure in every real environment; tests over plain HTTP override this
    // through configuration (Antiforgery:CookieSecurePolicy), test-side only.
    options.Cookie.SecurePolicy = builder.Configuration.GetValue("Antiforgery:CookieSecurePolicy", CookieSecurePolicy.Always);
});
// NOTE: the framework binds antiforgery tokens to the authenticated user's
// NameIdentifier claim. The WASM client must therefore fetch the token from
// GET /api/account/antiforgery/token *with its Authorization header* when calling
// customer-authenticated mutations (login/register/reset fetch anonymously).


builder.Services.AddHttpLogging(_ => { });

builder.Services.AddCors(options =>
{
    options.AddPolicy("ApiCors", policy =>
    {
        var corsSection = builder.Configuration.GetSection("Cors");
        var allowAnyOrigin = corsSection.GetValue<bool>("AllowAnyOrigin");

        // AllowCredentials is required: the storefront WASM origins are cross-origin to
        // the API and the customer session cookie/antiforgery cookie must flow on XHR.
        // AllowAnyOrigin cannot be combined with AllowCredentials, so dev "any origin"
        // mode echoes the request origin instead.
        if (allowAnyOrigin && (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")))
        {
            policy.SetIsOriginAllowed(_ => true).AllowCredentials();
        }
        else
        {
            var allowedOrigins = corsSection.GetSection("AllowedOrigins").Get<string[]>();
            if (allowedOrigins is null || allowedOrigins.Length == 0)
            {
                if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
                {
                    throw new InvalidOperationException(
                        "Cors:AllowedOrigins must contain at least one origin in non-development environments. " +
                        "Set via appsettings.json, user secrets, or Cors__AllowedOrigins__0 environment variable.");
                }
            }
            else
            {
                policy.WithOrigins(allowedOrigins).AllowCredentials();
            }
        }
        policy.AllowAnyHeader().AllowAnyMethod();
    });
});

// ── Rate Limiting ──

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("LoginPolicy", context =>
        CreateFixedWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "Login", 5, 15));

    options.AddPolicy("RegisterPolicy", context =>
        CreateFixedWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "Register", 10, 15));

    options.AddPolicy("PaymentPreferencePolicy", context =>
        CreateFixedWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "PaymentPreference", 30, 15));

    options.AddPolicy("CartPolicy", context =>
        CreateFixedWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "Cart", 60, 15));

    // Order creation is an anonymous, stock-deducting write; the sliding window
    // avoids the fixed-window 2x burst at window edges.
    options.AddPolicy("OrderPolicy", context =>
        CreateSlidingWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "Order", 10, 60));

    // Storefront payment-preference: the order token is identity-like (NAT-immune)
    // but must resolve to an existing order before it can become a partition key —
    // raw, unbounded header values never create partitions (memory-DoS guard).
    // The chained limiter enforces both the per-token window and the per-IP
    // window, so a client cycling many valid tokens is still capped by its IP.
    options.AddPolicy("StorefrontPaymentPreferencePolicy", context =>
        CreateChainedStorefrontPaymentPreferencePartition(
            context,
            context.RequestServices.GetRequiredService<IConfiguration>(),
            context.RequestServices.GetRequiredService<IMemoryCache>()));

    // Antiforgery token issuance (task-issue-9): every call stores a new
    // antiforgery cookie, so an unthrottled loop inflates cookies on the
    // client and burns server crypto. Tight per-IP budget; the WASM client
    // fetches one token per session restore / mutation batch, well under it.
    // Sliding window avoids the fixed-window 2x burst at window edges.
    options.AddPolicy("AntiforgeryPolicy", context =>
        CreateSlidingWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "Antiforgery", 10, 60));

    // Anonymous public reads (storefront catalog, public stores, marketplace
    // search): one shared, deliberately generous per-IP budget. The sliding
    // window smooths the fixed-window 2x burst at window edges for bursty
    // catalog browsing.
    options.AddPolicy("PublicReadPolicy", context =>
        CreateSlidingWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "PublicRead", 100, 60));

    // Generous budget for authenticated customer API usage (address book, orders):
    // protects the endpoints from runaway clients without disturbing normal shoppers.
    options.AddPolicy("AuthenticatedApiPolicy", context =>
        CreateFixedWindowPartition(context, context.RequestServices.GetRequiredService<IConfiguration>(), "AuthenticatedApi", 100, 15));

    options.OnRejected = async (context, cancellationToken) =>
    {
        var policyName = context.HttpContext.GetEndpoint()?.Metadata
            .GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? "LoginPolicy";

        var sectionName = policyName.EndsWith("Policy", StringComparison.Ordinal)
            ? policyName[..^"Policy".Length]
            : policyName;

        var section = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetSection($"RateLimiting:{sectionName}");
        var ws = section.GetValue<int>("WindowSeconds");
        var wm = section.GetValue<int>("WindowMinutes", 15);

        // Policies with sub-partitions (e.g. StorefrontPaymentPreference:Token|Ip)
        // keep their windows in the sub-sections; sliding-window limiters don't
        // emit Retry-After metadata, so fall back to the configured window.
        if (ws <= 0)
        {
            ws = section.GetSection("Token").GetValue<int>("WindowSeconds");
        }

        var retryAfterSeconds = ws > 0 ? ws : wm * 60;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            retryAfterSeconds = (int)retryAfter.TotalSeconds;
        }

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString();

        var waitText = retryAfterSeconds < 60
            ? $"{retryAfterSeconds} segundos"
            : $"{retryAfterSeconds / 60} {(retryAfterSeconds / 60 == 1 ? "minuto" : "minutos")}";
        var response = new { error = $"Demasiados intentos. Intente nuevamente en {waitText}", retryAfter = retryAfterSeconds };
        await context.HttpContext.Response.WriteAsJsonAsync(response, cancellationToken);
    };
});

// ── Output Caching ──

// Server-side cache for the anonymous public reads tagged with
// [OutputCache(PolicyName = "PublicRead")]. Default output-cache rules pair
// cleanly with the 404/400 contract: only 200 GET/HEAD responses without
// cookies or an Authorization header are stored, and the cache key is the
// scheme + host + port + path + full query string, so per-subdomain entries
// never cross. The TTL must stay below the Blazor client's own freshness
// windows (2–5 min) so the caches compose instead of compounding staleness.
builder.Services.AddOutputCache(options =>
{
    // Built at registration from startup configuration — appsettings, environment
    // and test overrides are already applied by this point (there is no
    // "compiled on first use" late binding here).
    options.AddPolicy("PublicRead", cachePolicy => cachePolicy
        .Expire(TimeSpan.FromSeconds(builder.Configuration.GetValue("Caching:PublicReadSeconds", 60)))
        // The CORS policy echoes the request Origin with credentials; varying
        // by Origin keeps a cached response from being replayed to another
        // origin with the wrong Access-Control-Allow-Origin.
        .SetVaryByHeader("Origin"));
});

// ── Health Checks ──
var posHealthUrl = builder.Configuration["PosSettings:PosBaseUrl"]
    ?? builder.Configuration["services__pos__http__0"]
    ?? "";

builder.Services.AddHealthChecks()
    .AddCheck<PostgreSqlHealthCheck>("PostgreSQL")
    .AddCheck<MercadoPagoHealthCheck>("mercado_pago")
    .AddCheck("api", () => HealthCheckResult.Healthy("API is running"))
    .AddAsyncCheck("pos", async ct =>
    {
        if (string.IsNullOrWhiteSpace(posHealthUrl))
            return HealthCheckResult.Healthy("POS URL not configured — skipping");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var response = await client.GetAsync(posHealthUrl, ct);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("POS is reachable")
                : HealthCheckResult.Unhealthy($"POS returned {(int)response.StatusCode}");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy($"POS unreachable: {ex.Message}");
        }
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
builder.Services.Configure<ArggonStores.Domain.Configuration.MercadoPagoApplicationSettings>(
    builder.Configuration.GetSection("MercadoPagoApplication"));
var mercadopagoFallbackEnabled = builder.Configuration.GetValue<bool>("PosSettings:MercadoPago:FallbackEnabled", false);

builder.Services.AddSingleton(sp =>
{
    var posSettings = sp.GetRequiredService<IOptions<PosSettings>>().Value;

    // The deprecated global PosSettings.MercadoPago block is only honored as an explicit
    // rollback fallback (design D6). In per-store mode the env-var credentials are not
    // injected into the global block; store credentials come from StoreSettings.
    if (mercadopagoFallbackEnabled)
    {
        var envAccessToken = Environment.GetEnvironmentVariable("MERCADOPAGO_ACCESS_TOKEN")
            ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__AccessToken");
        var envPublicKey = Environment.GetEnvironmentVariable("MERCADOPAGO_PUBLIC_KEY")
            ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__PublicKey");
        if (!string.IsNullOrWhiteSpace(envAccessToken))
            posSettings.MercadoPago.AccessToken = envAccessToken;
        if (!string.IsNullOrWhiteSpace(envPublicKey))
            posSettings.MercadoPago.PublicKey = envPublicKey;
    }

    // The webhook secret is application-level (the signature MercadoPago attaches to
    // every marketplace notification), so it is always fed from configuration — in
    // per-store mode it is the fallback for stores that have no per-store secret.
    var envWebhookSecret = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
        ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__WebhookSecret");
    if (!string.IsNullOrWhiteSpace(envWebhookSecret))
        posSettings.MercadoPago.WebhookSecret = envWebhookSecret;

    var envApiBaseUrl = Environment.GetEnvironmentVariable("ARGGONSTORES_API_BASE_URL")
        ?? Environment.GetEnvironmentVariable("PosSettings__ApiBaseUrl");
    if (!string.IsNullOrWhiteSpace(envApiBaseUrl))
        posSettings.ApiBaseUrl = envApiBaseUrl;
    return posSettings;
});
builder.Services.AddInfrastructure(
    builder.Configuration,
    registerDbContext: !builder.Environment.IsEnvironment("Testing"));

if (!builder.Environment.IsEnvironment("Testing"))
{
    // Adds the Entra ID token provider to the existing PosDbContext registration for
    // Azure Flexible Server mode. No-op in dev container mode (credentials present),
    // keeping a single registration path for dev and prod.
    builder.EnrichAzureNpgsqlDbContext<PosDbContext>();
}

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
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    var path = context.HttpContext.Request.Path;
                    if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }
                    return Task.CompletedTask;
                }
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
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    var path = context.HttpContext.Request.Path;
                    if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }
                    return Task.CompletedTask;
                }
            };
        });
}

builder.Services.AddMemoryCache();
builder.Services.AddAuthorization(options =>
{
    // Customer subject (design D6): the JWT SubjectType claim issued by
    // JwtTokenGenerator.GenerateCustomerAccessToken. Applied to /api/account endpoints
    // that require an authenticated customer.
    options.AddPolicy("Customer", policy => policy.RequireClaim(CustomClaims.SubjectType, CustomClaims.CustomerSubjectType));

    // Bare [Authorize] (staff controllers) must reject customer-subject tokens: a customer
    // JWT has no Role claim, so role-checked endpoints already fail; this extends the
    // protection to endpoints that only require authentication. Staff tokens carry no
    // SubjectType claim and are unaffected.
    options.DefaultPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => ctx.User.FindFirst(CustomClaims.SubjectType)?.Value != CustomClaims.CustomerSubjectType)
        .Build();
});

builder.Services.AddHostedService<RefreshTokenCleanupService>();

var oauthRefreshSection = builder.Configuration.GetSection("OAuthTokenRefresh");
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.MercadoPagoOAuthTokenRefreshService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.MercadoPagoOAuthTokenRefreshService>>(),
    initialDelay: TimeSpan.FromSeconds(oauthRefreshSection.GetValue("InitialDelaySeconds", 60)),
    period: TimeSpan.FromSeconds(oauthRefreshSection.GetValue("RefreshIntervalSeconds", 3600)),
    refreshBeforeDays: oauthRefreshSection.GetValue("RefreshBeforeDays", 150)));

var webhookWorkerSection = builder.Configuration.GetSection("WebhookWorker");
builder.Services.AddHostedService(sp => new WebhookEventProcessingService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<WebhookEventProcessingService>>(),
    pollInterval: TimeSpan.FromSeconds(webhookWorkerSection.GetValue("PollIntervalSeconds", 3)),
    leaseDuration: TimeSpan.FromMinutes(webhookWorkerSection.GetValue("LeaseDurationMinutes", 5)),
    baseBackoff: TimeSpan.FromSeconds(webhookWorkerSection.GetValue("BaseBackoffSeconds", 30)),
    maxBackoff: TimeSpan.FromMinutes(webhookWorkerSection.GetValue("MaxBackoffMinutes", 15)),
    retentionCheckInterval: TimeSpan.FromHours(webhookWorkerSection.GetValue("RetentionCheckIntervalHours", 24)),
    batchSize: webhookWorkerSection.GetValue("BatchSize", 10),
    maxAttempts: webhookWorkerSection.GetValue("MaxAttempts", 10),
    retentionDays: webhookWorkerSection.GetValue("RetentionDays", 30)));

// Application services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IStorefrontProductService, StorefrontProductService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddSingleton<ICartUpsertBarrier, NoopCartUpsertBarrier>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IOrderChangedPublisher, SignalROrderChangedPublisher>();
builder.Services.AddScoped<IWebhookEventProcessor, WebhookEventProcessor>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<ISaleService, SaleService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IStoreService, StoreService>();
builder.Services.AddScoped<IStoreProductService, StoreProductService>();
builder.Services.AddScoped<IStoreInventoryService, StoreInventoryService>();
builder.Services.AddScoped<IMarketplaceSearchService, MarketplaceSearchService>();
builder.Services.AddScoped<IStoreProductPriceService, StoreProductPriceService>();
builder.Services.AddScoped<ICashShiftService, CashShiftService>();
builder.Services.AddScoped<IStoreSettingsService, StoreSettingsService>();
builder.Services.AddScoped<IReceiptService, ReceiptService>();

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

// Validate MercadoPago configuration - fail fast in production. The deprecated global
// PosSettings.MercadoPago block is validated and fed to the global static
// MercadoPagoConfig.AccessToken only when the rollback fallback flag is enabled
// (design D6). In per-store mode the global block is not read for payment runtime, so no
// global credentials are required and the static is never mutated.
var isProduction = !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing");
var isMercadoPagoEnabled = mercadopagoFallbackEnabled
    && builder.Configuration.GetValue<bool>("PosSettings:MercadoPago:Enabled", true);

if (isMercadoPagoEnabled)
{
    if (!string.IsNullOrWhiteSpace(mercadoPagoAccessToken))
    {
        if (isProduction && IsPlaceholderValue(mercadoPagoAccessToken))
        {
            throw new InvalidOperationException(
                "MercadoPago AccessToken has placeholder value. Set MERCADOPAGO_ACCESS_TOKEN to a valid token.");
        }
        MercadoPago.Config.MercadoPagoConfig.AccessToken = mercadoPagoAccessToken;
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
}

var configApiBaseUrl = builder.Configuration["PosSettings:ApiBaseUrl"]
    ?? builder.Configuration["ARGGONSTORES_API_BASE_URL"];
var apiBaseUrl = Environment.GetEnvironmentVariable("ARGGONSTORES_API_BASE_URL")
    ?? Environment.GetEnvironmentVariable("PosSettings__ApiBaseUrl")
    ?? configApiBaseUrl;

if (isMercadoPagoEnabled)
{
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
}

var app = builder.Build();

ConfigureForwardedHeaders(app);

app.UseExceptionHandler(appBuilder =>
{
    appBuilder.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        var traceId = context.TraceIdentifier;

        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (exception is not null)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GlobalExceptionHandler");
            logger.LogError(exception, "Unhandled exception processing request {TraceId}", traceId);
        }

        var json = JsonSerializer.Serialize(new
        {
            error = "Internal Server Error",
            statusCode = 500,
            traceId
        });
        await context.Response.WriteAsync(json);
    });
});

app.UseStaticFiles();
app.UseHttpLogging();
app.UseRouting();
app.UseCors("ApiCors");
app.UseRateLimiter();
app.UseOutputCache();
app.UseMiddleware<SubdomainMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name is "PostgreSQL",
    ResponseWriter = WriteDetailedResponse
});

app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name is "mercado_pago",
    ResponseWriter = WriteDetailedResponse
});

app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name is "api" or "pos",
    ResponseWriter = WriteDetailedResponse
});

app.MapControllers();
app.MapHub<OrdersHub>("/hubs/orders");
app.MapFallbackToFile("index.html");

// Database migration and seeding (skip in Testing environment)
if (!app.Environment.IsEnvironment("Testing"))
{
    var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrate");
    var seedData = app.Configuration.GetValue<bool>("Database:SeedData");

    if (autoMigrate || seedData)
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        if (autoMigrate)
        {
            await dbContext.Database.MigrateAsync();
        }

        if (seedData)
        {
            await DataSeeder.SeedAsync(scope.ServiceProvider);
        }
    }
}

app.Run();

public partial class Program
{
    private static RateLimitPartition<string> CreateFixedWindowPartition(
        HttpContext context,
        IConfiguration config,
        string sectionName,
        int defaultPermits,
        int defaultWindowMinutes)
    {
        var section = config.GetSection($"RateLimiting:{sectionName}");
        var ws = section.GetValue<int>("WindowSeconds");
        var wm = section.GetValue<int>("WindowMinutes", defaultWindowMinutes);
        var pl = section.GetValue<int>("PermitLimit", defaultPermits);
        var window = ws > 0 ? TimeSpan.FromSeconds(ws) : TimeSpan.FromMinutes(wm);

        return RateLimitPartition.GetFixedWindowLimiter(
            ResolveClientIp(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = pl,
                Window = window,
                QueueLimit = 0
            });
    }

    private static RateLimitPartition<string> CreateSlidingWindowPartition(
        HttpContext context,
        IConfiguration config,
        string sectionName,
        int defaultPermits,
        int defaultWindowSeconds)
    {
        var section = config.GetSection($"RateLimiting:{sectionName}");
        var ws = section.GetValue<int>("WindowSeconds", defaultWindowSeconds);
        var pl = section.GetValue<int>("PermitLimit", defaultPermits);
        var window = TimeSpan.FromSeconds(ws > 0 ? ws : defaultWindowSeconds);
        var permits = pl > 0 ? pl : defaultPermits;

        return RateLimitPartition.GetSlidingWindowLimiter(
            ResolveClientIp(context),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = window,
                SegmentsPerWindow = 4,
                QueueLimit = 0
            });
    }

    // Shared limiter instances for the chained storefront payment-preference
    // policy. Token limiters must be shared across IPs and IP limiters across
    // tokens, so they cannot be owned (and disposed) by a single partition —
    // hence the non-owning chained wrapper below and static caches here.
    private static readonly ConcurrentDictionary<string, RateLimiter> StorefrontPaymentPreferenceTokenLimiters = new();
    private static readonly ConcurrentDictionary<string, RateLimiter> StorefrontPaymentPreferenceIpLimiters = new();
    private static readonly ConcurrentDictionary<string, RateLimiter> StorefrontPaymentPreferencePartitionLimiters = new();

    private static RateLimitPartition<string> CreateChainedStorefrontPaymentPreferencePartition(
        HttpContext context,
        IConfiguration config,
        IMemoryCache validatedTokenCache)
    {
        var tokenSection = config.GetSection("RateLimiting:StorefrontPaymentPreference:Token");
        var ipSection = config.GetSection("RateLimiting:StorefrontPaymentPreference:Ip");

        var tokenPermits = tokenSection.GetValue("PermitLimit", 10);
        var tokenWindow = TimeSpan.FromSeconds(tokenSection.GetValue("WindowSeconds", 60));
        var ipPermits = ipSection.GetValue("PermitLimit", 30);
        var ipWindow = TimeSpan.FromMinutes(ipSection.GetValue("WindowMinutes", 15));

        var ip = ResolveClientIp(context);
        var headerToken = context.Request.Headers["X-Order-Token"].FirstOrDefault();
        var validatedToken = TryGetValidatedOrderToken(context, headerToken, validatedTokenCache);

        // Composite partition key: "ip:<ip>" or "ip:<ip>|token:<token>".
        // Parsed IP addresses cannot contain '|', so the shapes never collide.
        // Without a validated token only the IP partition applies; the endpoint's
        // own token check still runs and rejects afterwards.
        var key = validatedToken is null ? $"ip:{ip}" : $"ip:{ip}|token:{validatedToken}";

        return RateLimitPartition.Get(key, _ =>
        {
            // Wrappers are cached under our own keyed dictionary so their growth
            // is bounded by the same idle-prune as the inner limiters — the
            // middleware's partition cache never evicts, and it must not dispose
            // shared inner limiters either (non-owning wrappers below).
            var limiter = StorefrontPaymentPreferencePartitionLimiters.GetOrAdd(key, _ =>
            {
                var ipLimiter = StorefrontPaymentPreferenceIpLimiters.GetOrAdd(
                    ip,
                    static (_, o) => new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = o.Permits,
                        Window = o.Window,
                        QueueLimit = 0
                    }),
                    (Permits: ipPermits, Window: ipWindow));

                if (validatedToken is null)
                {
                    return new NonOwningRateLimiter(ipLimiter);
                }

                var tokenLimiter = StorefrontPaymentPreferenceTokenLimiters.GetOrAdd(
                    validatedToken,
                    static (_, o) => new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = o.Permits,
                        Window = o.Window,
                        SegmentsPerWindow = 4,
                        QueueLimit = 0
                    }),
                    (Permits: tokenPermits, Window: tokenWindow));

                return new NonOwningChainedRateLimiter(tokenLimiter, ipLimiter);
            });

            // Opportunistic cleanup: token, IP and wrapper partitions accumulate
            // over the process lifetime; drop entries idle for more than twice
            // their window. A raced removal at worst restarts a fresh partition.
            if (StorefrontPaymentPreferencePartitionLimiters.Count > 1_000)
            {
                foreach (var (existingKey, existingLimiter) in StorefrontPaymentPreferencePartitionLimiters)
                {
                    if (existingLimiter.IdleDuration is { } idle && idle > ipWindow * 2)
                    {
                        StorefrontPaymentPreferencePartitionLimiters.TryRemove(KeyValuePair.Create(existingKey, existingLimiter));
                    }
                }
            }

            if (StorefrontPaymentPreferenceIpLimiters.Count > 1_000)
            {
                foreach (var (existingIp, existingIpLimiter) in StorefrontPaymentPreferenceIpLimiters)
                {
                    if (existingIpLimiter.IdleDuration is { } ipIdle && ipIdle > ipWindow * 2)
                    {
                        StorefrontPaymentPreferenceIpLimiters.TryRemove(KeyValuePair.Create(existingIp, existingIpLimiter));
                    }
                }
            }

            if (StorefrontPaymentPreferenceTokenLimiters.Count > 1_000)
            {
                foreach (var (existingToken, existingLimiter) in StorefrontPaymentPreferenceTokenLimiters)
                {
                    if (existingLimiter.IdleDuration is { } idle && idle > tokenWindow * 2)
                    {
                        StorefrontPaymentPreferenceTokenLimiters.TryRemove(KeyValuePair.Create(existingToken, existingLimiter));
                    }
                }
            }

            return limiter;
        });
    }

    /// <summary>
    /// Returns the header token only when it resolves to an existing order, so it
    /// is safe to use as a bounded partition key. Positive results are cached for
    /// 5 minutes; negative results are deliberately NOT cached so that a token
    /// created milliseconds earlier is validated immediately. The lookup is a
    /// single synchronous indexed query: partition functions are synchronous by
    /// design (no async overload in <see cref="RateLimiterOptions"/>), the query is
    /// the same one the endpoint performs anyway, and ASP.NET Core has no
    /// SynchronizationContext, so the synchronous call is safe here.
    /// </summary>
    private static string? TryGetValidatedOrderToken(HttpContext context, string? headerToken, IMemoryCache cache)
    {
        if (string.IsNullOrWhiteSpace(headerToken) || headerToken.Length > 128)
        {
            return null;
        }

        var cacheKey = $"validated-order-token:{headerToken}";
        if (cache.TryGetValue(cacheKey, out _))
        {
            return headerToken;
        }

        var db = context.RequestServices.GetRequiredService<PosDbContext>();
        var exists = db.EcommerceOrders
            .AsNoTracking()
            .Any(o => o.OrderToken == headerToken);

        if (!exists)
        {
            return null;
        }

        cache.Set(cacheKey, true, TimeSpan.FromMinutes(5));
        return headerToken;
    }

    /// <summary>
    /// Delegates to a shared limiter instance without owning it, so partition
    /// cache eviction never disposes a limiter that other partitions still use.
    /// </summary>
    private sealed class NonOwningRateLimiter(RateLimiter inner) : RateLimiter
    {
        public override TimeSpan? IdleDuration => inner.IdleDuration;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) => inner.AttemptAcquire(permitCount);

        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
            inner.AcquireAsync(permitCount, cancellationToken);

        public override RateLimiterStatistics GetStatistics() => inner.GetStatistics()!;

        protected override void Dispose(bool disposing)
        {
        }

        protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;
    }

    /// <summary>
    /// Chains two shared limiter instances without owning them: both inner
    /// limiters are shared across partitions (token limiters across IPs, IP
    /// limiters across tokens), so this wrapper must never dispose them when the
    /// partition cache evicts it. Attempt semantics mirror
    /// <see cref="ChainedRateLimiter"/>: permits are taken from both limiters and
    /// rolled back from the already-acquired ones when a later limiter rejects,
    /// and the failed lease (with its Retry-After metadata) is surfaced to the
    /// rate limiting middleware's OnRejected handler.
    /// </summary>
    private sealed class NonOwningChainedRateLimiter(RateLimiter first, RateLimiter second) : RateLimiter
    {
        // Expose the first limiter's idle state so idle wrappers can be pruned
        // from the partition dictionary (null would make them immortal).
        public override TimeSpan? IdleDuration => first.IdleDuration;

        protected override RateLimitLease AttemptAcquireCore(int permitCount)
        {
            var firstLease = first.AttemptAcquire(permitCount);
            if (!firstLease.IsAcquired)
            {
                return firstLease;
            }

            var secondLease = second.AttemptAcquire(permitCount);
            if (secondLease.IsAcquired)
            {
                return secondLease;
            }

            Rollback(firstLease);
            return secondLease;
        }

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
        {
            var firstLease = await first.AcquireAsync(permitCount, cancellationToken).ConfigureAwait(false);
            if (!firstLease.IsAcquired)
            {
                return firstLease;
            }

            var secondLease = await second.AcquireAsync(permitCount, cancellationToken).ConfigureAwait(false);
            if (secondLease.IsAcquired)
            {
                return secondLease;
            }

            Rollback(firstLease);
            return secondLease;
        }

        public override RateLimiterStatistics GetStatistics() => first.GetStatistics()!;

        // Inner limiters are shared across partitions — never dispose them.
        protected override void Dispose(bool disposing)
        {
        }

        protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

        private static void Rollback(RateLimitLease lease)
        {
            // Disposing a successful window lease replenishes its permits —
            // this mirrors the BCL ChainedRateLimiter's rollback logic.
            lease.Dispose();
        }
    }

    /// <summary>
    /// Applies Forwarded Headers Middleware as the first middleware so that
    /// <c>Connection.RemoteIpAddress</c> reflects the real client when the
    /// request arrives through a trusted reverse proxy (Aspire dev proxy,
    /// Azure Container Apps ingress, nginx, ...).
    /// <para>
    /// Trusted proxies are read from the <c>ForwardedHeaders</c> configuration
    /// section: <c>KnownProxies</c> accepts a list of IP addresses or CIDR
    /// networks (e.g. "10.0.0.0/8"), <c>KnownNetworks</c> accepts CIDR networks,
    /// and <c>ForwardLimit</c> (default 1) is the number of trusted hops.
    /// Forwarded headers coming from any other source are ignored, so clients
    /// cannot spoof <c>X-Forwarded-For</c> to escape rate-limit partitions.
    /// </para>
    /// </summary>
    private static void ConfigureForwardedHeaders(WebApplication app)
    {
        var section = app.Configuration.GetSection("ForwardedHeaders");
        var knownProxyEntries = section.GetSection("KnownProxies").GetChildren()
            .Select(c => c.Value!).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
        var knownNetworkEntries = section.GetSection("KnownNetworks").GetChildren()
            .Select(c => c.Value!).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1
        };

        // Clear the framework defaults (loopback network + IPv6 loopback) so
        // that ONLY the explicitly configured proxies are trusted — otherwise
        // a deployment behind no proxy would still honor spoofable headers
        // coming from the local machine.
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var entry in knownProxyEntries.Concat(knownNetworkEntries))
        {
            // Plain IP address → KnownProxies.
            if (IPAddress.TryParse(entry, out var ip))
            {
                options.KnownProxies.Add(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);
                continue;
            }

            // CIDR network (e.g. "10.0.0.0/8") → KnownIPNetworks.
            var slash = entry.IndexOf('/', StringComparison.Ordinal);
            if (slash > 0 && IPAddress.TryParse(entry[..slash], out var prefix) && int.TryParse(entry[(slash + 1)..], out var prefixLength))
            {
                var maxPrefix = prefix.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
                if (prefixLength >= 0 && prefixLength <= maxPrefix)
                {
                    options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefix, prefixLength));
                    continue;
                }
            }

            app.Logger.LogWarning(
                "ForwardedHeaders: invalid KnownProxies/KnownNetworks entry '{Entry}' was ignored. Expected an IP address or CIDR network.",
                entry);
        }

        if (options.KnownProxies.Count == 0 && options.KnownIPNetworks.Count == 0 && !app.Environment.IsDevelopment())
        {
            app.Logger.LogWarning(
                "ForwardedHeaders: no trusted proxies configured (ForwardedHeaders:KnownProxies/KnownNetworks). " +
                "X-Forwarded-For/X-Forwarded-Proto headers will be ignored and rate limiting will partition on the " +
                "direct connection IP. If this deployment sits behind a reverse proxy or ingress, configure the proxy " +
                "addresses or every client shares one rate-limit partition.");
        }

        app.UseForwardedHeaders(options);
    }

    private static string ResolveClientIp(HttpContext context)
    {
        // Forwarded Headers Middleware (see ConfigureForwardedHeaders) already
        // mapped X-Forwarded-For into Connection.RemoteIpAddress for requests
        // coming through trusted proxies. Manual header parsing here would let
        // untrusted clients spoof their rate-limit partition, so partitioning
        // always uses the connection's resolved remote address.
        return context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
    }

    private static async Task WriteDetailedResponse(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var utcNow = DateTime.UtcNow;
        var result = JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            timestamp = utcNow.ToString("o"),
            entries = report.Entries.ToDictionary(
                e => e.Key,
                e => new
                {
                    status = e.Value.Status.ToString(),
                    description = e.Value.Description,
                    checkedAt = utcNow.ToString("o")
                })
        });
        await context.Response.WriteAsync(result);
    }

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
