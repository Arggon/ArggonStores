using Microsoft.Extensions.DependencyInjection.Extensions;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Common;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.MercadoPago;
using ArggonStores.Infrastructure.Payments;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Emailing;
using ArggonStores.Infrastructure.Security;
using Azure.Identity;
using MercadoPago.Client.OAuth;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool registerDbContext = true)
    {
        if (registerDbContext)
        {
            var baseConnectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' not found.");

            var poolSection = configuration.GetSection("Database:ConnectionPool");
            var maxPoolSize = poolSection.GetValue<int>("MaxPoolSize", 80);
            var minPoolSize = poolSection.GetValue<int>("MinPoolSize", 5);
            var connectionLifetime = poolSection.GetValue<int>("ConnectionLifetimeSeconds", 600);
            var pruningInterval = poolSection.GetValue<int>("ConnectionPruningIntervalSeconds", 30);
            var commandTimeout = poolSection.GetValue<int>("CommandTimeoutSeconds", 60);
            var maxRetryCount = poolSection.GetValue<int>("MaxRetryCount", 3);
            var maxRetryDelay = poolSection.GetValue<int>("MaxRetryDelaySeconds", 10);

            var connBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString)
            {
                MaxPoolSize = maxPoolSize,
                MinPoolSize = minPoolSize,
                ConnectionLifetime = connectionLifetime,
                ConnectionPruningInterval = pruningInterval
            };

            services.AddDbContext<PosDbContext>(dbOptions =>
            {
                dbOptions.UseNpgsql(connBuilder.ConnectionString, npgsqlOptions =>
                {
                    npgsqlOptions.EnableRetryOnFailure(maxRetryCount, TimeSpan.FromSeconds(maxRetryDelay), null);
                    npgsqlOptions.CommandTimeout(commandTimeout);
                });
                dbOptions.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
            });
        }

        // ADR-0008 / #1006 S1: scoped tenant source for request and background scopes.
        services.AddTenantContext();

        services.AddDistributedMemoryCache();
        services.AddRepositories();
        services.AddSecurityServices(configuration);
        services.AddEmailSender(configuration);

        // Tax kill-switch (task-flag-disable-taxes): configuration-bound policy read
        // by SaleService/CartService/ReceiptService. Singleton: the underlying
        // IConfiguration lookup is thread-safe and the policy is stateless.
        services.AddSingleton<ITaxPolicy, ConfiguredTaxPolicy>();

        return services;
    }

    /// <summary>
    /// ADR-0008 / #1006: scoped <see cref="TenantContext"/> used by the API host and the
    /// DbScripts host, so the implementation and lifetime cannot drift. It starts unset
    /// (no store, not platform).
    /// </summary>
    public static IServiceCollection AddTenantContext(this IServiceCollection services)
    {
        services.AddScoped<ITenantContext, TenantContext>();
        return services;
    }

    public static IServiceCollection AddSecurityServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtSettings = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
        services.AddSingleton(jwtSettings);

        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<ITokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<ICustomerAccountService, CustomerAccountService>();
        services.AddScoped<ArggonStores.Application.Orders.IWithdrawalService, ArggonStores.Application.Orders.WithdrawalService>();

        // Data Protection key ring for per-store credential encryption at rest. ACA containers
        // have an ephemeral filesystem, so the key ring is persisted to Azure Blob Storage and
        // encrypted with an Azure Key Vault key when configured (design Risk 1): credentials
        // encrypted at rest stay decryptable across API restarts and replicas. When no URI is
        // configured (local dev) the default in-memory/file-system key ring is used.
        var dataProtection = services.AddDataProtection();
        var dataProtectionSection = configuration.GetSection("DataProtection");

        var dataProtectionBlobUri = dataProtectionSection["AzureBlobStorage:Uri"];
        if (!string.IsNullOrWhiteSpace(dataProtectionBlobUri))
        {
            dataProtection.PersistKeysToAzureBlobStorage(new Uri(dataProtectionBlobUri), new DefaultAzureCredential());
        }

        var dataProtectionKeyIdentifier = dataProtectionSection["AzureKeyVault:KeyIdentifier"];
        if (!string.IsNullOrWhiteSpace(dataProtectionKeyIdentifier))
        {
            dataProtection.ProtectKeysWithAzureKeyVault(new Uri(dataProtectionKeyIdentifier), new DefaultAzureCredential());
        }

        // Thread-safe: Data Protection purposes are safe to share across requests.
        services.AddSingleton<IStoreCredentialProtector, DataProtectionCredentialProtector>();

        // Scoped: reads StoreSettings via PosDbContext per request.
        services.AddScoped<IStoreMercadoPagoResolver, StoreMercadoPagoResolver>();

        // Marketplace OAuth onboarding / token rotation. OAuthClient is thread-safe
        // (same SDK client pattern as PaymentClient, registered as a singleton).
        services.AddSingleton(_ => new OAuthClient());
        services.AddScoped<IMercadoPagoOAuthService, MercadoPagoOAuthService>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMercadoPagoOAuthStateStore, MercadoPagoOAuthStateStore>();

        services.AddScoped<IMercadoPagoGateway, MercadoPagoGateway>();
        services.AddScoped<IMercadoPagoPaymentReader, MercadoPagoPaymentReader>();
        services.AddSingleton(_ => new PaymentClient());
        services.AddScoped(_ => new PreferenceClient());

        return services;
    }

    public static IServiceCollection AddRepositories(
        this IServiceCollection services)
    {
        // Repositories
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductImageRepository, ProductImageRepository>();
        services.AddScoped<IPlatformAuditRepository, PlatformAuditRepository>();
        // #1266 ops visibility/resolution for parked platform invoice hooks.
        services.AddScoped<ArggonStores.Application.Billing.Invoicing.Ops.IPlatformInvoiceOpsRepository,
            ArggonStores.Infrastructure.Billing.Invoicing.PlatformInvoiceOpsRepository>();
        services.AddScoped<IMonotributoTripwireAuditRepository, MonotributoTripwireAuditRepository>();
        services.AddScoped<ISaleRepository, SaleRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IWithdrawalRequestRepository, WithdrawalRequestRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IReportsRepository, ReportsRepository>();
        services.AddScoped<IStoreCustomerRepository, StoreCustomerRepository>();
        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<IStoreProductRepository, StoreProductRepository>();
        services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
        services.AddScoped<IStoreSettingsRepository, StoreSettingsRepository>();
        services.AddScoped<IMerchantAgreementAcceptanceRepository, MerchantAgreementAcceptanceRepository>();
        services.AddScoped<IMerchantAgreementDocumentRepository, MerchantAgreementDocumentRepository>();
        services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IMarketplaceSearchRepository, MarketplaceSearchRepository>();
        services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
        services.AddScoped<ISaleItemRepository, SaleItemRepository>();
        services.AddScoped<ICashShiftRepository, CashShiftRepository>();
        services.AddScoped<ICashTransactionRepository, CashTransactionRepository>();
        services.AddScoped<IWebhookEventRepository, WebhookEventRepository>();
        services.AddScoped<ISubscriptionPlanRepository, SubscriptionPlanRepository>();
        services.AddScoped<IStoreSubscriptionRepository, StoreSubscriptionRepository>();
        services.AddScoped<ISubscriptionCancellationRequestRepository, SubscriptionCancellationRequestRepository>();
        services.AddScoped<ISubscriptionConstanciaRepository, SubscriptionConstanciaRepository>();
        services.AddScoped<ISubscriptionChargeRefundAttemptRepository, SubscriptionChargeRefundAttemptRepository>();
        services.AddScoped<ISubscriptionConstanciaDeliveryRepository, SubscriptionConstanciaDeliveryRepository>();
        services.AddScoped<IEmailSendRecordRepository, EmailSendRecordRepository>();
        services.AddScoped<ArggonStores.Application.Export.IMerchantDataExportRepository, MerchantDataExportRepository>();

        // Unit of Work
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Price resolver
        services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();

        // Stock version service
        services.AddScoped<IStockVersionService, StockVersionService>();

        // DB exception inspection
        services.AddScoped<IDbExceptionInspector, NpgsqlDbExceptionInspector>();

        return services;
    }
}
