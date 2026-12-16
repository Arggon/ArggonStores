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
using ArggonStores.Api.Maintenance;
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
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Trace;
using Microsoft.Extensions.Logging;
QuestPDF.Settings.License = LicenseType.Community;

var commandLine = DataProtectionKeyRotationCommandLine.Parse(Environment.GetCommandLineArgs().Skip(1).ToArray());
if (commandLine.UsageError is { } usageError)
{
    Console.Error.WriteLine($"ArggonStores.Api: {usageError}");
    Console.Error.WriteLine(DataProtectionKeyRotationCommandLine.Usage);
    Environment.ExitCode = 2;
    return;
}

var builder = WebApplication.CreateBuilder(commandLine.IsMaintenance ? [] : args);

if (commandLine.IsMaintenance)
{
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Services.Configure<KeyManagementOptions>(options => options.AutoGenerateKeys = false);
}

builder.AddServiceDefaults();

builder.Services.AddOpenTelemetry().WithTracing(tracing =>
{
    tracing.AddProcessor(new HubQueryStringRedactingProcessor());
});

builder.WebHost.ConfigureKestrel(options =>
{
    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
    {
        options.ListenAnyIP(5000);
    }
});

builder.Services.AddScoped<ArggonStores.Api.Filters.StoreAccessGateFilter>();
builder.Services.AddControllers(options =>
    {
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
        VaryByHeader = "Origin"
    };
});

builder.Services.AddSignalR();

builder.Services.Configure<CustomerSessionCookieOptions>(
    builder.Configuration.GetSection(CustomerSessionCookieOptions.SectionName));

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AccountController.AntiforgeryHeaderName;
    options.Cookie.Name = "arggonstores.antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Configuration.GetValue("Antiforgery:CookieSecurePolicy", CookieSecurePolicy.Always);
});


builder.Services.AddHttpLogging(_ => { });

builder.Services.AddCors(options =>
{
    options.AddPolicy("ApiCors", policy =>
    {
        var corsSection = builder.Configuration.GetSection("Cors");
        var allowAnyOrigin = corsSection.GetValue<bool>("AllowAnyOrigin");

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

builder.Services.AddAppRateLimiting();


builder.Services.AddOutputCache(options =>
{
    options.AddPolicy(CachePolicies.PublicRead, cachePolicy => cachePolicy
        .Expire(TimeSpan.FromSeconds(builder.Configuration.GetValue("Caching:PublicReadSeconds", 60)))
        .SetVaryByHeader("Origin"));
});

var posHealthUrl = builder.Configuration["PosSettings:PosBaseUrl"]
    ?? builder.Configuration["services__pos__http__0"]
    ?? "";

if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<PaymentIndexesStartupCheck>();
}

builder.Services.AddSingleton(ProcessStartTime.OfCurrentProcess());
builder.Services.AddSingleton<ReconcileHealthEndpoint>();

builder.Services.AddHealthChecks()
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
builder.Services.AddValidatedOptions<ArggonStores.Application.Billing.BillingOptions, ArggonStores.Api.Options.BillingOptionsValidator>(
    builder.Configuration,
    ArggonStores.Application.Billing.BillingOptions.SectionName);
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
builder.Services.AddInternationalTransferOptions(builder.Configuration);
builder.Services.AddScoped<ArggonStores.Application.Privacy.IInternationalTransferConsentService, ArggonStores.Application.Privacy.InternationalTransferConsentService>();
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
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformSubscriptionInvoiceOutbox,
    ArggonStores.Infrastructure.Billing.Invoicing.PlatformSubscriptionInvoiceOutbox>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformSubscriptionInvoiceStore,
    ArggonStores.Infrastructure.Billing.Invoicing.PlatformSubscriptionInvoiceStore>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformSubscriptionInvoiceProcessor,
    ArggonStores.Application.Billing.Invoicing.PlatformSubscriptionInvoiceProcessor>();
builder.Services.AddOptions<ArggonStores.Application.Billing.Receptor.BillingReceptorOptions>()
    .Bind(builder.Configuration.GetSection(ArggonStores.Application.Billing.Receptor.BillingReceptorOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<ArggonStores.Application.Billing.Receptor.BillingReceptorOptions>, ArggonStores.Api.Options.BillingReceptorOptionsValidator>();
builder.Services.AddReceptorConditionSource(builder.Configuration);
builder.Services.AddScoped<ArggonStores.Application.Billing.Receptor.IReceptorConditionCatalog,
    ArggonStores.Application.Billing.Receptor.ReceptorConditionCatalog>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Receptor.IReceptorProfileRepository,
    ArggonStores.Infrastructure.Billing.Receptor.ReceptorProfileRepository>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Receptor.IReceptorProfileService,
    ArggonStores.Application.Billing.Receptor.ReceptorProfileService>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.Ops.IPlatformInvoiceOpsService,
    ArggonStores.Application.Billing.Invoicing.Ops.PlatformInvoiceOpsService>();
builder.Services.AddScoped<ArggonStores.Application.Billing.Invoicing.IPlatformFiscalIssuerResolver,
    ArggonStores.Infrastructure.Billing.Invoicing.PlatformFiscalIssuerResolver>();


if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddSingleton<ArggonStores.Application.Billing.Invoicing.IPlatformInvoicePdfRenderer,
        ArggonStores.Infrastructure.Billing.Invoicing.StubPlatformInvoicePdfRenderer>();
    builder.Services.AddSingleton<ArggonStores.Application.Billing.Invoicing.IPlatformInvoicePdfBlobStore,
        ArggonStores.Infrastructure.Billing.Invoicing.InMemoryPlatformInvoicePdfBlobStore>();
}
builder.Services.Configure<ArggonStores.Application.Billing.CorsOriginOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Billing.CorsOriginOptions.SectionName));
builder.Services.AddCorsOriginValidation();
builder.Services.Configure<ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions>(
    builder.Configuration.GetSection(ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions.SectionName));
{
    var platformMp = builder.Configuration.GetSection(ArggonStores.Infrastructure.Billing.PlatformMercadoPagoOptions.SectionName);
    var envToken = Environment.GetEnvironmentVariable("MERCADOPAGO_PLATFORM_ACCESS_TOKEN")
        ?? Environment.GetEnvironmentVariable("PlatformMercadoPago__AccessToken");
    var envWebhook = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
        ?? Environment.GetEnvironmentVariable("PlatformMercadoPago__WebhookSecret");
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

    if (mercadopagoFallbackEnabled)
    {
        var envAccessToken = Environment.GetEnvironmentVariable("MERCADOPAGO_ACCESS_TOKEN")
            ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__AccessToken");
        var envPublicKey = Environment.GetEnvironmentVariable("MERCADOPAGO_PUBLIC_KEY")
            ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__PublicKey");
#pragma warning disable CS0618
        if (!string.IsNullOrWhiteSpace(envAccessToken))
            posSettings.MercadoPago.AccessToken = envAccessToken;
        if (!string.IsNullOrWhiteSpace(envPublicKey))
            posSettings.MercadoPago.PublicKey = envPublicKey;
#pragma warning restore CS0618
    }

    var envWebhookSecret = Environment.GetEnvironmentVariable("MERCADOPAGO_WEBHOOK_SECRET")
        ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__WebhookSecret");
#pragma warning disable CS0618
    if (!string.IsNullOrWhiteSpace(envWebhookSecret))
        posSettings.MercadoPago.WebhookSecret = envWebhookSecret;
#pragma warning restore CS0618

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
    builder.EnrichNpgsqlDbContext<PosDbContext>();
}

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
    options.AddPolicy("Customer", policy => policy.RequireClaim(CustomClaims.SubjectType, CustomClaims.CustomerSubjectType));

    options.AddPolicy(StaffAuthDefaults.StoreScopePolicy, policy => policy
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => ctx.User.FindFirst(CustomClaims.SubjectType)?.Value != CustomClaims.CustomerSubjectType)
        .RequireAssertion(ctx => ctx.User.GetStoreId() is not null));

    options.DefaultPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => ctx.User.FindFirst(CustomClaims.SubjectType)?.Value != CustomClaims.CustomerSubjectType)
        .Build();
});

var jobsEnabled = builder.Configuration.GetValue("Jobs:Enabled", true);
builder.Services.AddHostedService<ArggonStores.Api.Services.MonotributoIssuerCuitWarningService>();
builder.Services.AddSingleton<ArggonStores.Api.Services.IMercadoPagoReconcileSweepLock,
    ArggonStores.Api.Services.PostgresMercadoPagoReconcileSweepLock>();
var reservationSection = builder.Configuration.GetSection("Orders:Reservation");
var paymentRetryPolicy = new PaymentRetryPolicy(
    TimeSpan.FromMinutes(reservationSection.GetValue("CardTtlMinutes", PaymentRetryPolicy.DefaultCardTtlMinutes)));

if (jobsEnabled)
{
    builder.Services.AddHostedService(sp => new RefreshTokenCleanupService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<RefreshTokenCleanupService>>(),
        timeProvider: sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddHostedService(sp => new ExpiredPasswordResetCleanupService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<ExpiredPasswordResetCleanupService>>(),
        timeProvider: sp.GetRequiredService<TimeProvider>()));

    var oauthRefreshSection = builder.Configuration.GetSection("OAuthTokenRefresh");
    builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.MercadoPagoOAuthTokenRefreshService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<ArggonStores.Api.Services.MercadoPagoOAuthTokenRefreshService>>(),
        initialDelay: TimeSpan.FromSeconds(oauthRefreshSection.GetValue("InitialDelaySeconds", 60)),
        period: TimeSpan.FromSeconds(oauthRefreshSection.GetValue("RefreshIntervalSeconds", 3600)),
        refreshBeforeDays: oauthRefreshSection.GetValue("RefreshBeforeDays", 150)));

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

    var constanciaJobSection = builder.Configuration.GetSection("Billing:ConstanciaJob");
    builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.ConstanciaOverdueService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<ArggonStores.Api.Services.ConstanciaOverdueService>>(),
        initialDelay: TimeSpan.FromSeconds(constanciaJobSection.GetValue("InitialDelaySeconds", 180)),
        period: TimeSpan.FromSeconds(constanciaJobSection.GetValue("PeriodSeconds", 3600)),
        timeProvider: sp.GetRequiredService<TimeProvider>()));
    builder.Services.AddHostedService<ArggonStores.Api.Services.ArrepentimientoRefundService>();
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

    var invoicingJobSection = builder.Configuration.GetSection("Billing:InvoicingJob");
    builder.Services.AddHostedService(sp => new ArggonStores.Api.Services.PlatformSubscriptionInvoiceService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<ArggonStores.Api.Services.PlatformSubscriptionInvoiceService>>(),
        initialDelay: TimeSpan.FromSeconds(invoicingJobSection.GetValue("InitialDelaySeconds", 120)),
        period: TimeSpan.FromSeconds(invoicingJobSection.GetValue("PeriodSeconds", 60)),
        timeProvider: sp.GetRequiredService<TimeProvider>()));

    builder.Services.AddHostedService<ArggonStores.Api.Services.MercadoPagoOrderReconcileService>();
}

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
builder.Services.AddMerchantAgreementOptions(builder.Configuration);
builder.Services.AddScoped<ArggonStores.Application.Legal.IMerchantAgreementAcceptanceService, ArggonStores.Application.Legal.MerchantAgreementAcceptanceService>();
builder.Services.AddScoped<IStoreService, StoreService>();
builder.Services.AddScoped<IStoreProductService, StoreProductService>();
builder.Services.AddScoped<IStoreInventoryService, StoreInventoryService>();
builder.Services.AddScoped<IMarketplaceSearchService, MarketplaceSearchService>();
builder.Services.Configure<ArggonStores.Application.Federation.CloudFederationOptions>(
    builder.Configuration.GetSection(ArggonStores.Application.Federation.CloudFederationOptions.SectionName));
builder.Services.AddScoped<ArggonStores.Application.Federation.IFederationDirectoryService, ArggonStores.Application.Federation.FederationDirectoryService>();
builder.Services.AddScoped<ArggonStores.Application.Federation.ICloudFederationSyncCoordinator, ArggonStores.Application.Federation.CloudFederationSyncCoordinator>();
if (jobsEnabled && !builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<ArggonStores.Api.Services.CloudFederationSyncService>();
}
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

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromSeconds(31_536_000);
    options.IncludeSubDomains = true;
    options.Preload = false;
});



var app = builder.Build();

if (commandLine.Command is { } keyRotation)
{
    Environment.ExitCode = await DataProtectionKeyRotation.RunAsync(app, keyRotation, Console.Out, Console.Error);
    await app.DisposeAsync();
    return;
}

if (ArcaReceptorRegistration.IsEnabledButUnconfigured(builder.Configuration))
{
    app.Logger.LogWarning(
        "Billing:Receptor:Arca:Enabled=true but the CUIT/certificate are not configured; " +
        "keeping ConfigSeedReceptorConditionSource (fail-closed). Configure the CUIT and certificate settings first.");
}

if (EmailDeliveryConfigWarning.Find(builder.Configuration) is { } emailDeliveryGap)
{
    app.Logger.LogWarning(
        "Billing email delivery is enabled ({EnabledFlags}) but the email configuration is incomplete: " +
        "missing {MissingKeys}. Acuse/constancia email will not be delivered until these are configured.",
        string.Join(", ", emailDeliveryGap.EnabledFlags),
        string.Join(", ", emailDeliveryGap.MissingKeys));
}

app.UseAppForwardedHeaders();

if (app.Environment.IsProductionLike())
{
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
app.UsePlatformAdminGate();
app.UsePlatformAdminAuthLockout();
app.UseAuthorization();
app.UsePlatformAdminWriteRateLimit();
app.UseMiddleware<ArggonStores.Api.Middleware.TenantContextMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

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

app.MapMethods("/health/reconcile", ["GET", "HEAD"],
        (ReconcileHealthEndpoint endpoint, HttpContext context) => endpoint.WriteAsync(context))
    .AllowAnonymous();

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
ArggonStores.Api.Startup.AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(app);
app.MapHub<OrdersHub>("/hubs/orders");
app.MapFallbackToFile("index.html");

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
    internal static async Task WriteSanitizedResponse(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var utcNow = DateTime.UtcNow;
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ArggonStores.HealthChecks");
        foreach (var (name, entry) in report.Entries)
        {
            if (entry.Status != HealthStatus.Healthy)
            {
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
