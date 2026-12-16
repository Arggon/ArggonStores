using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Common;

public class ProductionTenantTestFactory : IntegrationTestFactory
{
    private readonly Action<IServiceCollection>? _configureServices;
    private readonly Action<IConfigurationBuilder>? _configureConfiguration;

    public ProductionTenantTestFactory(
        string connectionString,
        Action<IServiceCollection>? configureServices = null,
        Action<IConfigurationBuilder>? configureConfiguration = null,
        bool? useAppRole = null)
        : base(connectionString, useAppRole: useAppRole)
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
