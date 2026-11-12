using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

// Billing email deep links (task-billing-email-deeplink-public-base): deploy-prod.sh always passes
// Parameters__billing_public_app_base_url=$POS_ORIGIN (the effective public origin), and the AppHost
// only injects the Billing__PublicAppBaseUrl env var when that parameter is configured, so
// acuse/constancia "Mi suscripción" links are absolute on the public origin (SPA route
// /inventory/subscription). Unset = unchanged (root-relative link), so local dev never prompts.
// Publishes to bicep in a temp dir: no containers, no Azure.
public sealed class AppHostPublishBillingPublicAppBaseUrlTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-billing-base-" + Guid.NewGuid().ToString("N"));

    private async Task<string> PublishApiBicepAsync(params string[] extra)
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            .. extra,
        ]);
        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));
        return Regex.Replace(
            await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep")), @"\s+", " ");
    }

    private const string ParameterKey = "Parameters:billing_public_app_base_url=";

    [Fact]
    public async Task Publish_WithBillingPublicAppBaseUrl_InjectsTheEnvVar()
    {
        // ProdDeployParameters are parsed from deploy-prod.sh, so this also proves the deploy script
        // hands the parameter to `aspire deploy` (its value resolves to a dummy because it is $POS_ORIGIN).
        var parameters = AppHostPublishAutoMigrateTests.ProdDeployParameters;
        Assert.Contains(parameters, p => p.StartsWith(ParameterKey, StringComparison.Ordinal));

        var flat = await PublishApiBicepAsync(parameters);

        Assert.Contains("name: 'Billing__PublicAppBaseUrl' value: billing_public_app_base_url_value", flat);
    }

    [Fact]
    public async Task Publish_WithoutBillingPublicAppBaseUrl_AddsNothing()
    {
        var parameters = AppHostPublishAutoMigrateTests.ProdDeployParameters
            .Where(p => !p.StartsWith(ParameterKey, StringComparison.Ordinal))
            .ToArray();

        var flat = await PublishApiBicepAsync(parameters);

        Assert.DoesNotContain("Billing__PublicAppBaseUrl", flat);
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
