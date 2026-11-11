using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

// API custom domain (domain step 2, docs/runbooks/public-origin.md): deploy-prod.sh passes
// Parameters:api-custom-domain + api-custom-domain-certificate only when API_CUSTOM_DOMAIN and
// API_CUSTOM_DOMAIN_CERTIFICATE are set. The published api.bicep must then declare the custom
// domain bound to that managed certificate (so every `aspire deploy` keeps the binding) and use
// https://<domain> as ARGGONSTORES_API_BASE_URL (MP webhook notification_url). Unset = no
// customDomains block and the endpoint-derived base URL, as before. Half a configuration fails
// before publishing. Publishes to bicep in a temp dir: no containers, no Azure.
public sealed class AppHostPublishApiCustomDomainTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-domain-" + Guid.NewGuid().ToString("N"));

    private async Task<string> PublishApiBicepAsync(params string[] extra)
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            .. AppHostPublishAutoMigrateTests.ProdDeployParameters,
            .. extra,
        ]);
        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));
        return Regex.Replace(
            await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep")), @"\s+", " ");
    }

    [Fact]
    public async Task Publish_WithCustomDomain_DeclaresManagedCertBindingAndPublicBaseUrl()
    {
        var flat = await PublishApiBicepAsync(
            "Parameters:api-custom-domain=api.arggonstores.com",
            "Parameters:api-custom-domain-certificate=mc-aca-env-api-arggonstores");

        Assert.Contains("customDomains: [ { name: api_custom_domain", flat);
        Assert.Contains("bindingType: (api_custom_domain_certificate != '') ? 'SniEnabled' : 'Disabled'", flat);
        Assert.Contains("/managedCertificates/${api_custom_domain_certificate}", flat);
        Assert.Contains("name: 'ARGGONSTORES_API_BASE_URL' value: 'https://api.arggonstores.com'", flat);
        // External ingress (the default FQDN) is untouched: old-host webhooks keep working.
        Assert.Contains("external: true", flat);
    }

    [Fact]
    public async Task Publish_WithoutCustomDomain_IsUnchanged()
    {
        var flat = await PublishApiBicepAsync();

        Assert.DoesNotContain("customDomains", flat);
        Assert.DoesNotContain("api_custom_domain", flat);
        Assert.Contains("name: 'ARGGONSTORES_API_BASE_URL'", flat);
        Assert.DoesNotContain("arggonstores.com", flat);
    }

    [Fact]
    public async Task Publish_KeepBindingMode_KeepsTheBindingButUsesTheEndpointBaseUrl()
    {
        // Rollback step 1 (API_PUBLIC_HOST = Container App FQDN): binding, DNS and cert stay, new
        // payments' notification_url goes back to the endpoint-derived (FQDN) base URL.
        var flat = await PublishApiBicepAsync(
            "Parameters:api-custom-domain=api.arggonstores.com",
            "Parameters:api-custom-domain-certificate=mc-aca-env-api-arggonstores",
            "Parameters:api-public-host=api.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io");

        Assert.Contains("customDomains: [ { name: api_custom_domain", flat);
        Assert.Contains("/managedCertificates/${api_custom_domain_certificate}", flat);
        Assert.Contains("name: 'ARGGONSTORES_API_BASE_URL'", flat);
        Assert.DoesNotContain("value: 'https://api.arggonstores.com'", flat);
    }

    [Fact]
    public async Task Publish_PublicHostEqualToTheCustomDomain_IsTheNormalStep2Mode()
    {
        var flat = await PublishApiBicepAsync(
            "Parameters:api-custom-domain=api.arggonstores.com",
            "Parameters:api-custom-domain-certificate=mc-aca-env-api-arggonstores",
            "Parameters:api-public-host=api.arggonstores.com");

        Assert.Contains("name: 'ARGGONSTORES_API_BASE_URL' value: 'https://api.arggonstores.com'", flat);
    }

    [Theory]
    [InlineData("Parameters:api-custom-domain=api.arggonstores.com")]
    [InlineData("Parameters:api-custom-domain-certificate=mc-aca-env-api-arggonstores")]
    // L5: one normalization point (deploy-prod.sh); the AppHost rejects raw values.
    [InlineData("Parameters:api-custom-domain=Api.ArggonStores.com", "Parameters:api-custom-domain-certificate=mc-1")]
    [InlineData("Parameters:api-custom-domain=api.arggonstores.com", "Parameters:api-custom-domain-certificate=bad name;x")]
    // api-public-host: only the custom domain, or a *.azurecontainerapps.io host with a domain configured.
    [InlineData("Parameters:api-custom-domain=api.arggonstores.com", "Parameters:api-custom-domain-certificate=mc-1", "Parameters:api-public-host=evil.example.com")]
    [InlineData("Parameters:api-public-host=api.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io")]
    public async Task InvalidCustomDomainConfiguration_FailsBeforePublishing(params string[] config)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => PublishApiBicepAsync(config));

        var inner = ex is AggregateException agg ? agg.Flatten().InnerExceptions.First() : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }
        Assert.IsType<InvalidOperationException>(inner);
        Assert.Matches("api-(custom-domain|public-host)", inner.Message);
        Assert.False(File.Exists(Path.Combine(_outputPath, "api", "api.bicep")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
