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
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ArggonStores.Api.HealthChecks;
using ArggonStores.Api.Auth;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Api.Controllers;
using ArggonStores.Api.ForwardedHeaders;
using ArggonStores.Api.Hubs;
using ArggonStores.Api.Middleware;
using ArggonStores.Api.Observability;
using ArggonStores.Api.Extensions;
using ArggonStores.Api.Options;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using ArggonStores.Api.Services;
using QuestPDF.Infrastructure;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using MercadoPago.Config;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Trace;
QuestPDF.Settings.License = LicenseType.Community;
// SYSLIB0014: the ServicePointManager.SecurityProtocol line that used to live here was
// removed, not replaced — on .NET 10 ServicePointManager no longer affects SslStream or
// HttpClient (the only HTTP paths this API uses; there is no HttpWebRequest/WebClient
// usage anywhere), so the setting was dead. TLS 1.2/1.3 come from the OS defaults.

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
builder.Services.AddScoped<ArggonStores.Api.Filters.StoreAccessGateFilter>();
builder.Services.AddControllers(options =>
    {
        // #973 Slice 2: subscription access gate (no-op when Billing:SubscriptionsEnabled is false).
        options.Filters.AddService<ArggonStores.Api.Filters.StoreAccessGateFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddOptions<MvcOptions>().Configure<IConfiguration>((options, config) =>
{
    options.CacheProfiles[CachePolicies.PublicRead] = new CacheProfile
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
// Policy definitions, partition keying and the chained storefront
// payment-preference limiter live in RateLimiting/ (task-issue-38).
builder.Services.AddAppRateLimiting();

// ── Output Caching ──

// Server-side cache for the anonymous public reads tagged with
// [OutputCache(PolicyName = CachePolicies.PublicRead)]. Default output-cache rules pair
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
    options.AddPolicy(CachePolicies.PublicRead, cachePolicy => cachePolicy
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

if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<PaymentIndexesStartupCheck>();
}

builder.Services.AddHealthChecks()
    // Framework timeout as a backstop; the checks also bound themselves (HealthCheckTimeout).
    .AddCheck<PostgreSqlHealthCheck>("PostgreSQL", timeout: TimeSpan.FromSeconds(4))
    .AddCheck<MercadoPagoHealthCheck>("mercado_pago", timeout: TimeSpan.FromSeconds(4))
    .AddCheck<PaymentIndexesHealthCheck>("payment_indexes", failureStatus: HealthStatus.Degraded)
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
            return HealthCheckResult.Unhealthy("POS unreachable", ex);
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
builder.Services.Configure<ArggonStores.Application.Billing.BillingOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Billing.BillingOptions.SectionName));

builder.Services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<ArggonStores.Application.Billing.BillingOptions>, ArggonStores.Api.Options.BillingOptionsValidator>();
builder.Services.AddOptions<ArggonStores.Application.Billing.BillingOptions>().ValidateOnStart();
builder.Services.AddOptions<ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions>()
    .PostConfigure<Microsoft.Extensions.Options.IOptions<ArggonStores.Application.Billing.BillingOptions>>((mp, billing) =>
    {
        mp.AllowLiveArrepentimientoRefunds = billing.Value.ArrepentimientoLiveRefundsEnabled;
    });
builder.Services.Configure<ArggonStores.Application.Orders.WithdrawalOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Orders.WithdrawalOptions.SectionName));
builder.Services.Configure<ArggonStores.Application.Orders.ReconcileOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Orders.ReconcileOptions.SectionName));
builder.Services.Configure<ArggonStores.Application.Retention.RetentionOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Retention.RetentionOptions.SectionName));
builder.Services.AddSingleton<ArggonStores.Application.Billing.IStoreAccessEvaluator, ArggonStores.Application.Billing.StoreAccessEvaluator>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IStoreSubscriptionAccessCache, ArggonStores.Application.Billing.StoreSubscriptionAccessCache>();
builder.Services.AddScoped<ArggonStores.Application.Billing.ISubscriptionPlanCatalog, ArggonStores.Application.Billing.SubscriptionPlanCatalog>();
builder.Services.AddScoped<ArggonStores.Application.Billing.ITrialSubscriptionOnRegister, ArggonStores.Application.Billing.TrialSubscriptionOnRegister>();
builder.Services.AddScoped<ArggonStores.Application.Billing.ISubscriptionBillingQueries, ArggonStores.Application.Billing.SubscriptionBillingQueries>();
builder.Services.AddScoped<ArggonStores.Application.Billing.ITrialLifecycleGapProcessor, ArggonStores.Application.Billing.TrialLifecycleGapProcessor>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IBandEvaluationProcessor, ArggonStores.Application.Billing.BandEvaluationProcessor>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IStoreVolumeSnapshotSource, ArggonStores.Infrastructure.Billing.SaleStoreVolumeSnapshotSource>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IStartPreapprovalHandler, ArggonStores.Application.Billing.StartPreapprovalHandler>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IRequestSelfServiceCancelHandler, ArggonStores.Application.Billing.RequestSelfServiceCancelHandler>();
builder.Services.AddSingleton<ArggonStores.Application.Billing.Constancia.IConstanciaTemplateRenderer, ArggonStores.Application.Billing.Constancia.LegalConstanciaTemplateRenderer>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Constancia.IConstanciaDelivery, ArggonStores.Application.Billing.Constancia.EmailConstanciaDelivery>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Constancia.IConstanciaViewDelivery, ArggonStores.Application.Billing.Constancia.ConstanciaViewDelivery>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Constancia.ISubscriptionConstanciaQueries, ArggonStores.Application.Billing.Constancia.SubscriptionConstanciaQueries>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Constancia.IConstanciaOverdueTracker, ArggonStores.Application.Billing.Constancia.ConstanciaOverdueTracker>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Constancia.IEmailAcuseReconcileTracker, ArggonStores.Application.Billing.Constancia.EmailAcuseReconcileTracker>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IArrepentimientoRefundTracker, ArggonStores.Application.Billing.ArrepentimientoRefundTracker>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Monotributo.IMonotributoTripwireTracker, ArggonStores.Application.Billing.Monotributo.MonotributoTripwireTracker>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Monotributo.IMonotributoRollingIngresoQuery, ArggonStores.Infrastructure.Billing.Monotributo.MonotributoRollingIngresoQuery>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Monotributo.IMonotributoPayingMrrQuery, ArggonStores.Infrastructure.Billing.Monotributo.MonotributoPayingMrrQuery>();
builder.Services.AddScoped<ArggonStores.Application.Billing.IApplySubscriptionPayment, ArggonStores.Application.Billing.ApplySubscriptionPayment>();
builder.Services.AddScoped<ArggonStores.Application.Billing.ISubscriptionBillingLedger, ArggonStores.Infrastructure.Billing.SubscriptionBillingLedger>();
// #974 Slice 2b: platform subscription invoice outbox (worker no-op unless Billing:PlatformInvoicingEnabled).
// The ARCA adapter (#2d) and platform issuer seed register the remaining ports when they land.
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformSubscriptionInvoiceOutbox,
    ArggonStores.Infrastructure.Billing.Invoicing.PlatformSubscriptionInvoiceOutbox>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformSubscriptionInvoiceStore,
    ArggonStores.Infrastructure.Billing.Invoicing.PlatformSubscriptionInvoiceStore>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformSubscriptionInvoiceProcessor,
    ArggonStores.Application.Billing.Invoicing.PlatformSubscriptionInvoiceProcessor>();
// #974 receptor (task-974-receptor-doc-required): single config point Billing:Receptor. The seed
// stays EMPTY until the contador signs the CondicionIVAReceptorId table (fail-closed). #1266 Q1
// option (b) adds ArcaReceptorConditionSource behind the same seam (inert unless enabled AND
// configured); task-974-rece-wsfe-adapter remains the blocked WSFE issuance/numbering slice.
builder.Services.AddOptions<ArggonStores.Application.Billing.Receptor.BillingReceptorOptions>()
    .Bind(builder.Configuration.GetSection(ArggonStores.Application.Billing.Receptor.BillingReceptorOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<ArggonStores.Application.Billing.Receptor.BillingReceptorOptions>, ArggonStores.Api.Options.BillingReceptorOptionsValidator>();
// #1266 Q1 option (b): live FEParamGetCondicionIvaReceptor adapter. Registers
// ConfigSeedReceptorConditionSource (empty seed → fail-closed) unless Billing:Receptor:Arca is
// enabled AND the CUIT/certificate are wired. Inert by default; see ArcaReceptorRegistration.
builder.Services.AddReceptorConditionSource(builder.Configuration);
builder.Services.AddScoped<ArggonStores.Application.Billing.Receptor.IReceptorConditionCatalog,
    ArggonStores.Application.Billing.Receptor.ReceptorConditionCatalog>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Receptor.IReceptorProfileRepository,
    ArggonStores.Infrastructure.Billing.Receptor.ReceptorProfileRepository>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Receptor.IReceptorProfileService,
    ArggonStores.Application.Billing.Receptor.ReceptorProfileService>();
// #1266 ops visibility + audited resolution for parked NeedsReceptor hooks (PlatformAdmin,
// Billing:PlatformInvoiceOpsEnabled default off; never issues by itself).
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.Ops.IPlatformInvoiceOpsService,
    ArggonStores.Application.Billing.Invoicing.Ops.PlatformInvoiceOpsService>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformFiscalIssuerResolver,
    ArggonStores.Infrastructure.Billing.Invoicing.PlatformFiscalIssuerResolver>();
// #974 PDF/QR persistence: stub renderer + in-memory blob only in Development/Testing.
// Other environments leave PdfBlobUri null until a durable adapter is registered (#1256 M2).
if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddSingleton<ArggonStores.Application.Billing.Invoicing.IPlatformInvoicePdfRenderer,
        ArggonStores.Infrastructure.Billing.Invoicing.StubPlatformInvoicePdfRenderer>();
    builder.Services.AddSingleton<ArggonStores.Application.Billing.Invoicing.IPlatformInvoicePdfBlobStore,
        ArggonStores.Infrastructure.Billing.Invoicing.InMemoryPlatformInvoicePdfBlobStore>();
}
builder.Services.Configure<ArggonStores.Application.Billing.CorsOriginOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Billing.CorsOriginOptions.SectionName));
// Security P3 (#1267): malformed Cors:AllowedOrigins (PUBLIC_ORIGIN) fails startup in prod-like envs.
builder.Services.AddCorsOriginValidation();
builder.Services.Configure<ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions>(
    builder.Configuration.GetSection(ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions.SectionName));
// Env overrides (ADO / deploy) — never log values.
{
    var platformMp = builder.Configuration.GetSection(ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions.SectionName);
    // Architect H2: platform billing credentials stay on PlatformMercadoPago / 
    // MERCADOPAGO_PLATFORM_* only — never fall back to MercadoPagoApplication:AccessToken
    // (OAuth marketplace app token for GET /users/me). AppHost injects
    // PlatformMercadoPago__AccessToken from Parameters:mercadopago-platform-access-token.
    var envToken = Environment.GetEnvironmentVariable("MERCADOPAGO_PLATFORM_ACCESS_TOKEN")
        ?? Environment.GetEnvironmentVariable("PlatformMercadoPago__AccessToken");
    var envWebhook = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
        ?? Environment.GetEnvironmentVariable("PlatformMercadoPago__WebhookSecret");
    // Webhook secret may still share the AppHost Parameter with PosSettings for local
    // (same marketplace notification secret); Prefer PlatformMercadoPago:WebhookSecret.
    if (string.IsNullOrWhiteSpace(envWebhook))
        envWebhook = builder.Configuration["PosSettings:MercadoPago:WebhookSecret"];
    builder.Services.PostConfigure<ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions>(opts =>
    {
        if (!string.IsNullOrWhiteSpace(envToken))
            opts.AccessToken = envToken;
        else if (string.IsNullOrWhiteSpace(opts.AccessToken))
            opts.AccessToken = platformMp["AccessToken"] ?? "";
        if (!string.IsNullOrWhiteSpace(envWebhook))
            opts.WebhookSecret = envWebhook;
        else if (string.IsNullOrWhiteSpace(opts.WebhookSecret))
            opts.WebhookSecret = platformMp["WebhookSecret"] ?? "";
        var mode = builder.Configuration["PosSettings:MercadoPago:Mode"];
        if (string.Equals(mode, "production", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode, "prod", StringComparison.OrdinalIgnoreCase))
            opts.UseSandbox = false;
    });
}
builder.Services.AddSingleton(_ => new MercadoPago.Client.Preapproval.PreapprovalClient());
builder.Services.AddSingleton(_ => new MercadoPago.Client.AuthorizedPayment.AuthorizedPaymentClient());
builder.Services.AddScoped<ArggonStores.Application.Billing.IPlatformMercadoPagoClient, ArggonStores.Infrastructure.Billing.PlatformMercadoPagoClient>();
builder.Services.AddHostedService<ArggonStores.Api.Options.PlatformMercadoPagoStartupValidator>();
builder.Services.AddScoped<ArggonStores.Application.Retention.IOperationalPurgeProcessor, ArggonStores.Application.Retention.OperationalPurgeProcessor>();
builder.Services.AddScoped<ArggonStores.Application.Retention.IOperationalPurgeRepository, ArggonStores.Infrastructure.Retention.OperationalPurgeRepository>();
// Fail-fast validation of the currency values that reach the public storefront
// payload (task-issue-75): empty/oversized/control-character values abort startup
// instead of propagating silently. Defaults ("$" / "ARS") pass, so environments
// that do not configure PosSettings (Testing) are unaffected.
builder.Services.AddPosSettingsValidation();
builder.Services.Configure<ArggonStores.Domain.Webhooks.WebhookRequeueOptions>(builder.Configuration.GetSection(ArggonStores.Domain.Webhooks.WebhookRequeueOptions.SectionName));
builder.Services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<ArggonStores.Domain.Webhooks.WebhookRequeueOptions>, ArggonStores.Api.Options.WebhookRequeueOptionsValidator>();
builder.Services.AddOptions<ArggonStores.Domain.Webhooks.WebhookRequeueOptions>().ValidateOnStart();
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
        // CS0618 deliberate: the deprecated global block is only fed when the rollback
        // fallback switch (design D6) is explicitly enabled; the pragma is scoped to this
        // rollback path and goes away with it.
#pragma warning disable CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
        if (!string.IsNullOrWhiteSpace(envAccessToken))
            posSettings.MercadoPago.AccessToken = envAccessToken;
        if (!string.IsNullOrWhiteSpace(envPublicKey))
            posSettings.MercadoPago.PublicKey = envPublicKey;
#pragma warning restore CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
    }

    // The webhook secret is application-level (the signature MercadoPago attaches to
    // every marketplace notification), so it is always fed from configuration — in
    // per-store mode it is the fallback for stores that have no per-store secret.
    var envWebhookSecret = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
        ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__WebhookSecret");
    // CS0618 deliberate: same global block, read/written only as the webhook-secret
    // fallback for stores without a per-store secret (design D6).
#pragma warning disable CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)
    if (!string.IsNullOrWhiteSpace(envWebhookSecret))
        posSettings.MercadoPago.WebhookSecret = envWebhookSecret;
#pragma warning restore CS0618 // PosSettings.MercadoPago is kept only for the rollback fallback (design D6)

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

// JWT Authentication (staff scheme) + PlatformAdmin Entra scheme (#1093 S1 / ADR-0010 F12/F14/F18/F19).
var jwtSecret = builder.Configuration["Jwt:Secret"];
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "ArggonStores";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ArggonStores";

AuthenticationBuilder authBuilder;
if (builder.Environment.IsEnvironment("Testing"))
{
    authBuilder = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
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
                },
                OnTokenValidated = ArggonStores.Api.Auth.InactiveStoreTokenValidation.OnTokenValidated
            };
        });
}
else
{
    if (string.IsNullOrWhiteSpace(jwtSecret))
    {
        throw new InvalidOperationException("Jwt:Secret is not configured.");
    }

    authBuilder = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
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
                },
                OnTokenValidated = ArggonStores.Api.Auth.InactiveStoreTokenValidation.OnTokenValidated
            };
        });
}

authBuilder.AddPlatformAdminAuth(builder.Services, builder.Configuration, builder.Environment);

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

// The clock comes from DI (TimeProvider.System via AddAppRateLimiting's
// TryAddSingleton; a FakeTimeProvider in tests that replace the registration)
// so the cleanup schedule can be driven deterministically.
builder.Services.AddHostedService(sp => new RefreshTokenCleanupService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<RefreshTokenCleanupService>>(),
    timeProvider: sp.GetRequiredService<TimeProvider>()));

var oauthRefreshSection = builder.Configuration.GetSection("OAuthTokenRefresh");
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.MercadoPagoOAuthTokenRefreshService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.MercadoPagoOAuthTokenRefreshService>>(),
    initialDelay: TimeSpan.FromSeconds(oauthRefreshSection.GetValue("InitialDelaySeconds", 60)),
    period: TimeSpan.FromSeconds(oauthRefreshSection.GetValue("RefreshIntervalSeconds", 3600)),
    refreshBeforeDays: oauthRefreshSection.GetValue("RefreshBeforeDays", 150)));

// Storefront stock reservations (task-storefront-stock-reservation): pending orders
// release their reserved stock after a TTL. Orders:Reservation:* is optional.
var reservationSection = builder.Configuration.GetSection("Orders:Reservation");
// #885: one card window for the reservation expiry, the "Pagar ahora" retry window
// and the MercadoPago preference expiration (PaymentRetryPolicy).
var paymentRetryPolicy = new PaymentRetryPolicy(
    TimeSpan.FromMinutes(reservationSection.GetValue("CardTtlMinutes", PaymentRetryPolicy.DefaultCardTtlMinutes)));
if (reservationSection.GetValue("ExpiryEnabled", true))
{
    builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.OrderReservationExpiryService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<ArggonStores.Api.Services.OrderReservationExpiryService>>(),
        cardTtl: paymentRetryPolicy.Window,
        cashTtl: TimeSpan.FromMinutes(reservationSection.GetValue("CashPickupTtlMinutes", 1440)),
        period: TimeSpan.FromMinutes(reservationSection.GetValue("SweepIntervalMinutes", 5)),
        timeProvider: sp.GetRequiredService<TimeProvider>()));
}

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

// #973 Slice 4: trial lifecycle + gap-policy job (no-op while Billing:SubscriptionsEnabled is false).
var gapJobSection = builder.Configuration.GetSection("Billing:GapJob");
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.BandEvaluationService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.BandEvaluationService>>(),
    timeProvider: sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.TrialLifecycleGapService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.TrialLifecycleGapService>>(),
    initialDelay: TimeSpan.FromSeconds(gapJobSection.GetValue("InitialDelaySeconds", 120)),
    period: TimeSpan.FromSeconds(gapJobSection.GetValue("PeriodSeconds", 3600)),
    timeProvider: sp.GetRequiredService<TimeProvider>()));

// #745 B2: art. 10 ter constancia 72h overdue tracker (audit + metric; no external send).
var constanciaJobSection = builder.Configuration.GetSection("Billing:ConstanciaJob");
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.ConstanciaOverdueService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.ConstanciaOverdueService>>(),
    initialDelay: TimeSpan.FromSeconds(constanciaJobSection.GetValue("InitialDelaySeconds", 180)),
    period: TimeSpan.FromSeconds(constanciaJobSection.GetValue("PeriodSeconds", 3600)),
    timeProvider: sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHostedService<ArggonStores.Api.Services.ArrepentimientoRefundService>();
builder.Services.AddHostedService<ArggonStores.Api.Services.MonotributoIssuerCuitWarningService>();
var monotributoJobSection = builder.Configuration.GetSection("Billing:MonotributoTripwireJob");
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.MonotributoTripwireService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.MonotributoTripwireService>>(),
    initialDelay: TimeSpan.FromSeconds(monotributoJobSection.GetValue("InitialDelaySeconds", 420)),
    period: TimeSpan.FromSeconds(monotributoJobSection.GetValue("PeriodSeconds", 86400)),
    timeProvider: sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.EmailAcuseReconcileService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.EmailAcuseReconcileService>>()));
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.OperationalPurgeService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.OperationalPurgeService>>(),
    timeProvider: sp.GetRequiredService<TimeProvider>()));

// #974 Slice 2b: platform subscription invoice outbox (default off; manual mode does not call ARCA).
var invoicingJobSection = builder.Configuration.GetSection("Billing:InvoicingJob");
builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.PlatformSubscriptionInvoiceService(
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>>(),
    initialDelay: TimeSpan.FromSeconds(invoicingJobSection.GetValue("InitialDelaySeconds", 120)),
    period: TimeSpan.FromSeconds(invoicingJobSection.GetValue("PeriodSeconds", 60)),
    timeProvider: sp.GetRequiredService<TimeProvider>()));

// #748b MP order reconcile (shopper payments). Default Enabled=false until Gonzalo OK.
// #1089 P3: Postgres advisory lease so multi-replica ACA does not overlap sweeps.
builder.Services.AddSingleton<ArggonStores.Api.Services.IMercadoPagoReconcileSweepLock,
    ArggonStores.Api.Services.PostgresMercadoPagoReconcileSweepLock>();
builder.Services.AddHostedService<ArggonStores.Api.Services.MercadoPagoOrderReconcileService>();

// Application services
builder.Services.AddScoped<IStoreActivityChecker, StoreActivityChecker>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IPlatformCatalogService, PlatformCatalogService>();
builder.Services.AddScoped<ArggonStores.Application.Retention.IOperationalPurgeAuthorizationService, ArggonStores.Application.Retention.OperationalPurgeAuthorizationService>();
builder.Services.AddScoped<IStorefrontProductService, StorefrontProductService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddSingleton<ICartUpsertBarrier, NoopCartUpsertBarrier>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IOrderChangedPublisher, SignalROrderChangedPublisher>();
builder.Services.AddScoped<IWebhookEventProcessor, WebhookEventProcessor>();
builder.Services.AddScoped<ArggonStores.Application.Payments.IMercadoPagoPaymentVerifier, ArggonStores.Application.Payments.MercadoPagoPaymentVerifier>();
builder.Services.AddScoped<IMercadoPagoOrderReconciler, MercadoPagoOrderReconciler>();
builder.Services.AddSingleton(paymentRetryPolicy);
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<ISaleService, SaleService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ArggonStores.Application.Reports.IReportService, ArggonStores.Application.Reports.ReportService>();
builder.Services.Configure<ArggonStores.Application.Export.MerchantDataExportOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Export.MerchantDataExportOptions.SectionName));
builder.Services.AddSingleton<ArggonStores.Application.Export.IMerchantDataExportConcurrencyGate, ArggonStores.Application.Export.MerchantDataExportConcurrencyGate>();
builder.Services.AddScoped<ArggonStores.Application.Export.IMerchantDataExportService, ArggonStores.Application.Export.MerchantDataExportService>();
builder.Services.AddScoped<ArggonStores.Application.Customers.IStoreCustomerService, ArggonStores.Application.Customers.StoreCustomerService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
// ValidateOnStart: a malformed MerchantAgreement:Published stops startup instead of 500ing every store request (#1299 P2-1).
builder.Services.AddMerchantAgreementOptions(builder.Configuration);
builder.Services.AddScoped<ArggonStores.Application.Legal.IMerchantAgreementAcceptanceService, ArggonStores.Application.Legal.MerchantAgreementAcceptanceService>();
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
var isProduction = builder.Environment.IsProductionLike();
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

// HSTS for Production-like hosts (ACA ingress terminates TLS; Kestrel must emit the header —
// confirmed absent on prod /health at 2026-10-28). Conservative max-age; no preload (#982).
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromSeconds(31_536_000); // 365 days
    options.IncludeSubDomains = true;
    options.Preload = false;
});


// ADR-0008 / #1006 S1 Security P3: the Testing env enables the tenant probe and skips
// real JWT setup. Refuse to boot if Testing is set under Azure Container Apps (or any
// host that advertises CONTAINER_APP_NAME / WEBSITE_SITE_NAME).
if (builder.Environment.IsEnvironment("Testing")
    && (Environment.GetEnvironmentVariable("CONTAINER_APP_NAME") is { Length: > 0 }
        || Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is { Length: > 0 }
        || Environment.GetEnvironmentVariable("CONTAINER_APP_HOSTNAME") is { Length: > 0 }))
{
    throw new InvalidOperationException(
        "ASPNETCORE_ENVIRONMENT=Testing is not allowed on Azure Container Apps / App Service. " +
        "The Testing environment enables diagnostic endpoints and relaxed auth for integration tests only.");
}

var app = builder.Build();

if (ArcaReceptorRegistration.IsEnabledButUnconfigured(builder.Configuration))
{
    app.Logger.LogWarning(
        "Billing:Receptor:Arca:Enabled=true but the CUIT/certificate are not configured; " +
        "keeping ConfigSeedReceptorConditionSource (fail-closed). Wire the Key Vault references first.");
}

// task-email-billing-config-durable-deploy: no silent stop when a Billing email flag is on but the
// sender is not usable. Names the missing keys only (never values); does not fail startup. Set the
// values in the arggonstores-prod variable group and deploy — the AppHost re-declares the ACA env.
if (EmailDeliveryConfigWarning.Find(builder.Configuration) is { } emailDeliveryGap)
{
    app.Logger.LogWarning(
        "Billing email delivery is enabled ({EnabledFlags}) but the email configuration is incomplete: " +
        "missing {MissingKeys}. Acuse/constancia email will not be delivered until these are set in the " +
        "arggonstores-prod variable group and deployed (the Aspire AppHost is authoritative).",
        string.Join(", ", emailDeliveryGap.EnabledFlags),
        string.Join(", ", emailDeliveryGap.MissingKeys));
}

app.UseAppForwardedHeaders();

if (app.Environment.IsProductionLike())
{
    // After forwarded headers so Request.IsHttps reflects X-Forwarded-Proto from ACA.
    app.UseHsts();
}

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
// #1093 S1: F19 kill switch (404) + A3 admin-token-on-store-route (403).
app.UsePlatformAdminGate();
app.UsePlatformAdminAuthLockout();
app.UseAuthorization();
app.UsePlatformAdminWriteRateLimit();
// ADR-0008 / #1006 S1: after auth so JWT claims are available; storefront path
// resolves subdomain → ITenantContext.RunAs.
app.UseMiddleware<ArggonStores.Api.Middleware.TenantContextMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Issue #791: liveness vs readiness.
// - /health/live: the process is up (no dependencies), so a DB outage doesn't restart the container.
// - /health/ready: PostgreSQL + MercadoPago, each bounded to ~3s; /health: those plus api,
//   pos, payment_indexes. Unhealthy (e.g. DB unreachable) is 503 on both, so an unreachable
//   POS URL also makes /health (not /health/ready) return 503.
// All three are anonymous, so the writer only emits each check's status and a generic
// description; check details go to the server log (WriteSanitizedResponse).
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name is "api",
    ResponseWriter = WriteSanitizedResponse
});

app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name is "PostgreSQL" or "mercado_pago",
    ResponseWriter = WriteSanitizedResponse
});

app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name is "api" or "PostgreSQL" or "mercado_pago" or "payment_indexes" or "pos",
    ResponseWriter = WriteSanitizedResponse
});

if (app.Environment.IsEnvironment("Testing"))
{
    app.MapGet("/__test/tenant-context", (ArggonStores.Domain.Tenancy.ITenantContext tenant) =>
    {
        return Results.Json(new
        {
            hasStore = tenant.HasStore,
            isPlatform = tenant.IsPlatform,
            storeId = tenant.HasStore ? tenant.StoreId : (Guid?)null
        });
    });
}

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
    /// <summary>
    /// Issue #791: health endpoints are anonymous. Only the overall status and each check's
    /// status are returned, with a generic description; never the check's own description,
    /// exception text, upstream (MercadoPago, POS) messages or connection details.
    /// </summary>
    internal static async Task WriteSanitizedResponse(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var utcNow = DateTime.UtcNow;
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ArggonStores.HealthChecks");
        foreach (var (name, entry) in report.Entries)
        {
            if (entry.Status != HealthStatus.Healthy)
            {
                // Server-side detail. Descriptions are written without secrets; the exception is
                // logged as-is (Npgsql/HTTP messages carry no credentials).
                logger.LogWarning(entry.Exception, "Health check {Check} is {Status}: {Description}", name, entry.Status, entry.Description);
            }
        }

        var result = JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            timestamp = utcNow.ToString("o"),
            entries = report.Entries.ToDictionary(
                e => e.Key,
                e => new
                {
                    status = e.Value.Status.ToString(),
                    description = GenericDescription(e.Value.Status),
                    checkedAt = utcNow.ToString("o")
                })
        });
        await context.Response.WriteAsync(result);
    }

    internal static string GenericDescription(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => "OK",
        HealthStatus.Degraded => "Degraded; see the API logs",
        _ => "Unavailable; see the API logs"
    };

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
