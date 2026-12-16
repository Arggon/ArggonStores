using ArggonStores.Api.HealthChecks;
using ArggonStores.Api.Options;
using ArggonStores.Api.Services;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Tests.Build;

public class JobsEnabledHostedServiceTests
{
    private static readonly Type[] Workers =
    [
        typeof(RefreshTokenCleanupService),
        typeof(ExpiredPasswordResetCleanupService),
        typeof(MercadoPagoOAuthTokenRefreshService),
        typeof(OrderReservationExpiryService),
        typeof(WebhookEventProcessingService),
        typeof(BandEvaluationService),
        typeof(TrialLifecycleGapService),
        typeof(ConstanciaOverdueService),
        typeof(ArrepentimientoRefundService),
        typeof(MonotributoTripwireService),
        typeof(EmailAcuseReconcileService),
        typeof(OperationalPurgeService),
        typeof(PlatformSubscriptionInvoiceService),
        typeof(MercadoPagoOrderReconcileService),
        typeof(CloudFederationSyncService)
    ];

    private static readonly Type[] StartupServices =
    [
        typeof(PaymentIndexesStartupCheck),
        typeof(PlatformMercadoPagoStartupValidator),
        typeof(MonotributoIssuerCuitWarningService),
        typeof(LegacySelfSignupKeyWarning),
        typeof(EmailProviderOffWarningService)
    ];

    [Fact]
    public void Disabled_HostsTheStartupServicesAndNoWorker()
    {
        Assert.Equal(Sorted(StartupServices), HostedServices("false"));
    }

    [Fact]
    public void Absent_HostsTheStartupServicesAndEveryWorker()
    {
        Assert.Equal(Sorted([.. StartupServices, .. Workers]), HostedServices(null));
    }

    private static List<Type> HostedServices(string? jobsEnabled)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            if (jobsEnabled is not null)
            {
                builder.UseSetting("Jobs:Enabled", jobsEnabled);
            }

            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Settings()));
            builder.ConfigureTestServices(services => services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "dp-keys"))));
        });

        return factory.Services.GetServices<IHostedService>()
            .Select(service => service.GetType())
            .Where(type => type.Namespace!.StartsWith("ArggonStores", StringComparison.Ordinal))
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static List<Type> Sorted(IEnumerable<Type> types)
    {
        return types.OrderBy(type => type.Name, StringComparer.Ordinal).ToList();
    }

    private static Dictionary<string, string?> Settings()
    {
        return new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=unused;Password=unused",
            ["Database:AutoMigrate"] = "false",
            ["Database:SeedData"] = "false",
            ["Orders:Reservation:ExpiryEnabled"] = "true"
        };
    }
}
