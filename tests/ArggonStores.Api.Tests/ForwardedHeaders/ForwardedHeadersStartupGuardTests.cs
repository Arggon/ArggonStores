using ArggonStores.Api.ForwardedHeaders;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.ForwardedHeaders;









public class ForwardedHeadersStartupGuardTests
{
    [Fact]
    public void Production_WithoutTrustedProxies_FailsStartup()
    {
        using var app = BuildApp("Production");

        var exception = Assert.Throws<InvalidOperationException>(app.UseAppForwardedHeaders);

        Assert.Contains("AllowMissingKnownProxies", exception.Message);
        Assert.Contains("KnownNetworks", exception.Message);
    }

    [Fact]
    public void Production_WithoutTrustedProxies_WithExplicitOptOut_Starts()
    {
        using var app = BuildApp("Production", new Dictionary<string, string?>
        {
            ["ForwardedHeaders:AllowMissingKnownProxies"] = "true"
        });

        app.UseAppForwardedHeaders();
    }

    [Fact]
    public void Production_WithTrustedNetworkConfigured_Starts()
    {
        using var app = BuildApp("Production", new Dictionary<string, string?>
        {
            ["ForwardedHeaders:KnownNetworks:0"] = "10.0.0.0/8"
        });

        app.UseAppForwardedHeaders();
    }

    [Fact]
    public void Development_WithoutTrustedProxies_StartsWithWarning()
    {
        using var app = BuildApp("Development");

        app.UseAppForwardedHeaders();
    }

    private static WebApplication BuildApp(string environment, Dictionary<string, string?>? config = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Logging.ClearProviders();
        if (config is not null)
        {
            builder.Configuration.AddInMemoryCollection(config);
        }

        return builder.Build();
    }
}
