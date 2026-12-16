using ArggonStores.Application.Cart;
using ArggonStores.Application.Export;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Common;

public class IntegrationTestFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly string _apiConnectionString;
    private readonly bool _useAppRole;
    private readonly IReadOnlyDictionary<string, string?>? _extraConfig;
    private readonly Action<IServiceCollection>? _configureTestServices;

    public IntegrationTestFactory(
        string connectionString,
        IReadOnlyDictionary<string, string?>? extraConfig = null,
        Action<IServiceCollection>? configureTestServices = null,
        bool? useAppRole = null)
    {
        _connectionString = connectionString;
        _useAppRole = useAppRole ?? SharedPostgreSqlContainer.IsAppRoleEnabledFromEnvironment();
        _apiConnectionString = _useAppRole
            ? SharedPostgreSqlContainer.ToAppRoleConnectionString(connectionString)
            : connectionString;
        _extraConfig = extraConfig;
        _configureTestServices = configureTestServices;
    }

    public string ConnectionString => _connectionString;

    public string ApiConnectionString => _apiConnectionString;

    public bool UsesAppRole => _useAppRole;

    public static readonly IReadOnlyDictionary<string, string?> AgreementPublishedConfig =
        new Dictionary<string, string?> { ["MerchantAgreement:Published"] = "true" };

    public new HttpClient CreateClient()
    {
        var client = base.CreateClient();
        if (!client.DefaultRequestHeaders.Contains("X-Test-Partition"))
        {
            client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        }

        return client;
    }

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
                ["ConnectionStrings:DefaultConnection"] = _apiConnectionString
            };
            if (_extraConfig is not null)
            {
                foreach (var (k, v) in _extraConfig)
                    testConfig[k] = v;
            }
            config.AddInMemoryCollection(testConfig);
        });

        builder.ConfigureServices(services =>
        {
            services.AddDbContext<PosDbContext>(options =>
                options.UseNpgsql(_apiConnectionString));
            services.AddScoped<IStoreRepository, StoreRepository>();
            services.RemoveAll<IRateLimitPartitionKeyResolver>();
            services.AddSingleton<IRateLimitPartitionKeyResolver, TestRateLimitPartitionKeyResolver>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IProductRepository, ProductRepository>();
            services.AddScoped<IProductImageRepository, ProductImageRepository>();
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
            services.AddScoped<ICashShiftRepository, CashShiftRepository>();
            services.AddScoped<ICashTransactionRepository, CashTransactionRepository>();
            services.AddScoped<IStoreSettingsRepository, StoreSettingsRepository>();
            services.AddOptions<MerchantDataExportOptions>()
                .BindConfiguration(MerchantDataExportOptions.SectionName);
            services.AddSingleton<IMerchantDataExportConcurrencyGate, MerchantDataExportConcurrencyGate>();
            services.AddScoped<IMerchantDataExportRepository, MerchantDataExportRepository>();
            services.AddScoped<IStoreSubscriptionRepository, StoreSubscriptionRepository>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
            services.AddSingleton<ICartUpsertBarrier, CartUpsertGate>();

            var tenantRegistration = services.SingleOrDefault(d => d.ServiceType == typeof(ITenantContext));
            if (tenantRegistration is not null)
            {
                services.Remove(tenantRegistration);
            }

            services.AddScoped<ITenantContext, TenantContext>();
        });

        var keyRing = Path.Combine(AppContext.BaseDirectory, "dp-keys");
        Directory.CreateDirectory(keyRing);
        builder.ConfigureTestServices(services => services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keyRing))
            .SetApplicationName("ArggonStores.Tests"));

        if (_configureTestServices is not null)
        {
            builder.ConfigureTestServices(_configureTestServices);
        }
    }
}
