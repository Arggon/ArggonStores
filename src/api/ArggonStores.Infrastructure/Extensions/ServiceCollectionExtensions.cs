using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Common;
using ArggonStores.Application.Federation;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Federation;
using ArggonStores.Infrastructure.MercadoPago;
using ArggonStores.Infrastructure.Payments;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Emailing;
using ArggonStores.Infrastructure.Security;
using MercadoPago.Client.OAuth;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography.X509Certificates;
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
            var maxPoolSize = poolSection.GetValue<int>("MaxPoolSize", 20);
            var minPoolSize = poolSection.GetValue<int>("MinPoolSize", 1);
            var connectionLifetime = poolSection.GetValue<int>("ConnectionLifetimeSeconds", 600);
            var pruningInterval = poolSection.GetValue<int>("ConnectionPruningIntervalSeconds", 30);
            var commandTimeout = poolSection.GetValue<int>("CommandTimeoutSeconds", 60);
            var maxRetryCount = poolSection.GetValue<int>("MaxRetryCount", 3);
            var maxRetryDelay = poolSection.GetValue<int>("MaxRetryDelaySeconds", 10);

            var connBuilder = new NpgsqlConnectionStringBuilder(
                NpgsqlConnectionStrings.DisableGssEncryptionUnlessAsked(baseConnectionString))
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

        services.AddTenantContext();

        services.AddDistributedMemoryCache();
        services.AddRepositories();
        services.AddSecurityServices(configuration);
        services.AddEmailSender(configuration);

        services.AddSingleton<ITaxPolicy, ConfiguredTaxPolicy>();
        services.AddSingleton<IDeploymentModePolicy, ConfiguredDeploymentModePolicy>();
        services.AddHttpClient<ICloudFederationClient, HttpCloudFederationClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        return services;
    }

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

        var dataProtection = services.AddDataProtection();
        var dataProtectionSection = configuration.GetSection(DataProtectionStoreOptions.SectionName);
        var dataProtectionOptions = dataProtectionSection.Get<DataProtectionStoreOptions>() ?? new DataProtectionStoreOptions();
        services.AddOptions<DataProtectionStoreOptions>()
            .Bind(dataProtectionSection)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DataProtectionStoreOptions>, DataProtectionStoreValidator>();

        var dataProtectionFileSystemPath = dataProtectionOptions.FileSystemPath;
        if (!string.IsNullOrWhiteSpace(dataProtectionFileSystemPath))
        {
            Directory.CreateDirectory(dataProtectionFileSystemPath);
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionFileSystemPath));
        }

        var dataProtectionCertificatePath = dataProtectionOptions.CertificatePath;
        if (!string.IsNullOrWhiteSpace(dataProtectionCertificatePath))
        {
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(
                dataProtectionCertificatePath,
                dataProtectionOptions.CertificatePassword);
            dataProtection.ProtectKeysWithCertificate(certificate);
        }

        var dataProtectionPreviousCertificatePath = dataProtectionOptions.PreviousCertificatePath;
        if (!string.IsNullOrWhiteSpace(dataProtectionPreviousCertificatePath))
        {
            var previousCertificate = X509CertificateLoader.LoadPkcs12FromFile(
                dataProtectionPreviousCertificatePath,
                dataProtectionOptions.PreviousCertificatePassword);
            dataProtection.UnprotectKeysWithAnyCertificate(previousCertificate);
        }

        services.AddSingleton<IStoreCredentialProtector, DataProtectionCredentialProtector>();

        services.AddScoped<IStoreMercadoPagoResolver, StoreMercadoPagoResolver>();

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
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IProductImageRepository, ProductImageRepository>();
        services.AddScoped<IPlatformAuditRepository, PlatformAuditRepository>();
        services.AddScoped<ArggonStores.Application.Billing.Invoicing.Ops.IPlatformInvoiceOpsRepository,
            ArggonStores.Infrastructure.Billing.Invoicing.PlatformInvoiceOpsRepository>();
        services.AddScoped<IMonotributoTripwireAuditRepository, MonotributoTripwireAuditRepository>();
        services.AddScoped<ISaleRepository, SaleRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IMercadoPagoReconcileStateStore, MercadoPagoReconcileStateStore>();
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
        services.AddScoped<IDataTransferConsentRepository, DataTransferConsentRepository>();
        services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IMarketplaceSearchRepository, MarketplaceSearchRepository>();
        services.AddScoped<IFederatedStoreRepository, FederatedStoreRepository>();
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

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();

        services.AddScoped<IStockVersionService, StockVersionService>();

        services.AddScoped<IDbExceptionInspector, NpgsqlDbExceptionInspector>();

        return services;
    }
}
