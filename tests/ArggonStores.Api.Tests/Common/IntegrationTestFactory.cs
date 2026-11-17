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
    private readonly IReadOnlyDictionary<string, string?>? _extraConfig;
    private readonly Action<IServiceCollection>? _configureTestServices;

    public IntegrationTestFactory(
        string connectionString,
        IReadOnlyDictionary<string, string?>? extraConfig = null,
        Action<IServiceCollection>? configureTestServices = null)
    {
        _connectionString = connectionString;
        _extraConfig = extraConfig;
        _configureTestServices = configureTestServices;
    }

    /// <summary>
    /// The PostgreSQL connection string this factory was created with.
    /// </summary>
    public string ConnectionString => _connectionString;

    /// <summary>
    /// Opens the default-off self-signup gate (<c>MerchantAgreement:Published</c>,
    /// task-release-merchant-agreement-draft-gate) for suites that exercise a successful
    /// <c>POST /api/stores/register</c>. Gate-off behavior is pinned in <c>SelfSignupGateTests</c>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string?> AgreementPublishedConfig =
        new Dictionary<string, string?> { ["MerchantAgreement:Published"] = "true" };

    /// <summary>
    /// A client whose requests carry their own rate-limit partition.
    /// <para>
    /// A shared per-class host caches one limiter per partition key and a TestServer has no
    /// remote address, so without a partition header every test in the class would draw from
    /// one budget. Each client gets a unique <c>X-Test-Partition</c> value, which reproduces
    /// the per-test host of the old pattern for rate-limit tests while letting the class share
    /// one factory (task-tests-reuse-one-webapplicationfactory-per-test-class,
    /// task-test-factory-wave-2). A header the caller already set wins, so the explicit
    /// per-request-header pattern keeps working.
    /// </para>
    /// </summary>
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
                ["ConnectionStrings:DefaultConnection"] = _connectionString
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
            // In Testing env, AddInfrastructure skips the Npgsql DbContext — register it against the shared PostgreSQL container
            services.AddDbContext<PosDbContext>(options =>
                options.UseNpgsql(_connectionString));
            services.AddScoped<IStoreRepository, StoreRepository>();
            // Test seam: classes that share one host across tests claim a partition per
            // test through X-Test-Partition, so their rate-limit budgets stay per-test.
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
            services.AddScoped<ISaleItemRepository, SaleItemRepository>();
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

        // Keep the data-protection key ring inside the test output directory. The default
        // (~/.aspnet/DataProtection-Keys) needs a writable $HOME and is shared by everything
        // that runs on the machine; a read-only or missing HOME made every suite that
        // protects store credentials fail with "Read-only file system" while creating a key
        // (task-test-factory-wave-2). Per-output-directory keys are also more isolated.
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
