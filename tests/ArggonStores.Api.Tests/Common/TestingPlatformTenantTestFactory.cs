using ArggonStores.Domain.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Common;

public class TestingPlatformTenantTestFactory : IntegrationTestFactory
{
    private readonly Action<IServiceCollection>? _configureServices;

    public TestingPlatformTenantTestFactory(
        string connectionString,
        Action<IServiceCollection>? configureServices = null,
        bool? useAppRole = null)
        : base(connectionString, useAppRole: useAppRole)
    {
        _configureServices = configureServices;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureServices(services =>
        {
            var regs = services.Where(d => d.ServiceType == typeof(ITenantContext)).ToList();
            foreach (var reg in regs)
            {
                services.Remove(reg);
            }

            services.AddScoped<ITenantContext, TestingDefaultPlatformTenantContext>();
            _configureServices?.Invoke(services);
        });
    }
}
