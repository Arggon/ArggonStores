using ArggonStores.Application.Auth;
using ArggonStores.Application.Common;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Payments;
using ArggonStores.Infrastructure.Repositories;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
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

        services.AddDistributedMemoryCache();
        services.AddRepositories();
        services.AddSecurityServices(configuration);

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
        services.AddScoped<ISaleRepository, SaleRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<IStoreProductRepository, StoreProductRepository>();
        services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
        services.AddScoped<IStoreSettingsRepository, StoreSettingsRepository>();
        services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IMarketplaceSearchRepository, MarketplaceSearchRepository>();
        services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
        services.AddScoped<ISaleItemRepository, SaleItemRepository>();
        services.AddScoped<ICashShiftRepository, CashShiftRepository>();
        services.AddScoped<ICashTransactionRepository, CashTransactionRepository>();
        services.AddScoped<IWebhookEventRepository, WebhookEventRepository>();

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
