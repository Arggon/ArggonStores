using ArggonStores.Application.Cart;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Base <see cref="WebApplicationFactory{TEntryPoint}"/> for PostgreSQL-backed
/// integration tests. Encapsulates the wiring that every PostgreSQL test class
/// previously duplicated inline: the <c>Testing</c> environment, injection of the
/// per-class connection string, registration of <see cref="PosDbContext"/> against
/// Npgsql, and re-registration of the repositories/<see cref="IUnitOfWork"/> that
/// <c>AddInfrastructure</c> registers (which skips the DbContext in the Testing
/// environment).
/// </summary>
public class IntegrationTestFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    public IntegrationTestFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>
    /// The PostgreSQL connection string this factory was created with.
    /// </summary>
    public string ConnectionString => _connectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            var testConfig = new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                ["Jwt:Issuer"] = "ArggonStores",
                ["Jwt:Audience"] = "ArggonStores",
                ["Jwt:ExpiryHours"] = "8",
                ["ConnectionStrings:DefaultConnection"] = _connectionString
            };
            config.AddInMemoryCollection(testConfig);
        });

        builder.ConfigureServices(services =>
        {
            // In Testing env, AddInfrastructure skips the Npgsql DbContext — register it against the shared PostgreSQL container
            services.AddDbContext<PosDbContext>(options =>
                options.UseNpgsql(_connectionString));
            services.AddScoped<IStoreRepository, StoreRepository>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IProductRepository, ProductRepository>();
            services.AddScoped<ICategoryRepository, CategoryRepository>();
            services.AddScoped<ISaleRepository, SaleRepository>();
            services.AddScoped<IOrderRepository, OrderRepository>();
            services.AddScoped<ICustomerRepository, CustomerRepository>();
            services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
            services.AddScoped<IStockMovementRepository, StockMovementRepository>();
            services.AddScoped<ICartRepository, CartRepository>();
            services.AddScoped<IStoreProductRepository, StoreProductRepository>();
            services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
            services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
            services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
            services.AddScoped<ISaleItemRepository, SaleItemRepository>();
            services.AddScoped<ICashShiftRepository, CashShiftRepository>();
            services.AddScoped<ICashTransactionRepository, CashTransactionRepository>();
            services.AddScoped<IStoreSettingsRepository, StoreSettingsRepository>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
            services.AddSingleton<ICartUpsertBarrier, CartUpsertGate>();

            // ADR-0008 / #1006 S2: keep production TenantContext (fail-closed when unset)
            // as the integration default so missing RunAs surfaces as test failures.
            // Tests that truly need a platform-scoped DI default opt into
            // TestingPlatformTenantTestFactory.
            // Middleware still nests RunAs(storeId) on authenticated / storefront requests.
            var tenantRegistration = services.SingleOrDefault(d => d.ServiceType == typeof(ITenantContext));
            if (tenantRegistration is not null)
            {
                services.Remove(tenantRegistration);
            }

            services.AddScoped<ITenantContext, TenantContext>();
        });
    }
}
