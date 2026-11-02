using ArggonStores.Domain.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Opt-in factory: DI <see cref="ITenantContext"/> starts as
/// <see cref="TestingDefaultPlatformTenantContext"/> (platform for the scope).
/// Prefer the fail-closed <see cref="IntegrationTestFactory"/> default; use this
/// only when a test genuinely needs ambient platform without an explicit RunAs.
/// </summary>
public class TestingPlatformTenantTestFactory : IntegrationTestFactory
{
    private readonly Action<IServiceCollection>? _configureServices;

    public TestingPlatformTenantTestFactory(
        string connectionString,
        Action<IServiceCollection>? configureServices = null)
        : base(connectionString)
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
