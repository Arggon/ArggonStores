using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;









public sealed class AppHostPublishCorsOriginsTests : IDisposable
{
    private const string PublicOrigin = "https://arggonstores.com";
    private const string SwaOrigin = "https://lively-rock-0b3899b0f.7.azurestaticapps.net";

    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-cors-" + Guid.NewGuid().ToString("N"));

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
    public async Task Publish_WithAdditionalOrigins_AddsThemAfterPosOrigin()
    {
        var flat = await PublishApiBicepAsync(
            $"Parameters:pos_origin={PublicOrigin}",
            $"Parameters:cors-additional-origins={SwaOrigin.ToUpperInvariant()}/, https://legacy.arggon.test:8443 {SwaOrigin}");

        Assert.Contains("name: 'Cors__AllowedOrigins__0' value: pos_origin_value", flat);
        Assert.Contains($"name: 'Cors__AllowedOrigins__1' value: '{SwaOrigin}'", flat);
        Assert.Contains("name: 'Cors__AllowedOrigins__2' value: 'https://legacy.arggon.test:8443'", flat);

        Assert.DoesNotContain("Cors__AllowedOrigins__3", flat);
        Assert.Contains("name: 'PosSettings__StorefrontBaseUrl' value: pos_origin_value", flat);


        var host = new Uri(PublicOrigin).Host;
        Assert.Matches(
            $"name: 'MercadoPagoApplication__OAuthSuccessRedirectUri' value: 'https?://{Regex.Escape(host)}/inventory/store-settings'", flat);
        Assert.Matches(
            $"name: 'MercadoPagoApplication__OAuthFailureRedirectUri' value: 'https?://{Regex.Escape(host)}/inventory/store-settings'", flat);
    }

    [Fact]
    public async Task Publish_WithoutAdditionalOrigins_OnlyPosOriginIsAllowed()
    {
        var flat = await PublishApiBicepAsync();

        Assert.Contains("name: 'Cors__AllowedOrigins__0' value: pos_origin_value", flat);
        Assert.DoesNotContain("Cors__AllowedOrigins__1", flat);
    }

    [Theory]
    [InlineData("arggonstores.com")]
    [InlineData("http://arggonstores.com")]
    [InlineData("https://arggonstores.com/marketplace")]
    [InlineData("https://arggonstores.com?x=1")]

    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.1:5000")]
    public async Task InvalidAdditionalOrigin_FailsBeforePublishing(string bad)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => PublishApiBicepAsync(
            $"Parameters:cors-additional-origins={SwaOrigin},{bad}"));

        var inner = ex is AggregateException agg ? agg.Flatten().InnerExceptions.First() : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }
        Assert.IsType<InvalidOperationException>(inner);
        Assert.Contains("cors-additional-origins", inner.Message);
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
