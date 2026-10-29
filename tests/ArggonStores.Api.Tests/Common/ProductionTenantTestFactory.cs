using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Integration factory that keeps production <see cref="TenantContext"/> (fail-closed when
/// unset) instead of <see cref="TestingDefaultPlatformTenantContext"/>. Use for anonymous /
/// no-middleware regression tests that must prove a missing RunAs surfaces as 500.
/// </summary>
public class ProductionTenantTestFactory : IntegrationTestFactory
{
    private readonly Action<IServiceCollection>? _configureServices;
    private readonly Action<IConfigurationBuilder>? _configureConfiguration;

    public ProductionTenantTestFactory(
        string connectionString,
        Action<IServiceCollection>? configureServices = null,
        Action<IConfigurationBuilder>? configureConfiguration = null)
        : base(connectionString)
    {
        _configureServices = configureServices;
        _configureConfiguration = configureConfiguration;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        if (_configureConfiguration is not null)
        {
            builder.ConfigureAppConfiguration((_, config) => _configureConfiguration(config));
        }

        builder.ConfigureServices(services =>
        {
            var regs = services.Where(d => d.ServiceType == typeof(ITenantContext)).ToList();
            foreach (var reg in regs)
            {
                services.Remove(reg);
            }

            services.AddScoped<ITenantContext, TenantContext>();
            _configureServices?.Invoke(services);
        });
    }
}
