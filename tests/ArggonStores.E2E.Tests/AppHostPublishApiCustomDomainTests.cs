using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;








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

    [InlineData("Parameters:api-custom-domain=Api.ArggonStores.com", "Parameters:api-custom-domain-certificate=mc-1")]
    [InlineData("Parameters:api-custom-domain=api.arggonstores.com", "Parameters:api-custom-domain-certificate=bad name;x")]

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
