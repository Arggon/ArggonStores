using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

public sealed class AppHostPublishDataProtectionTests : IDisposable
{
    private const string Tag = "sha-0123456789abcdef0123456789abcdef01234567";
    private const string KeyStore = "https://stkeys.blob.core.windows.net/dataprotection-keys";

    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-dataprotection-" + Guid.NewGuid().ToString("N"));

    private async Task PublishAsync(string? keyStoreParameter)
    {
        var parameters = AppHostPublishAutoMigrateTests.ProdDeployParameters
            .Where(p => !p.StartsWith("Parameters:api-image-tag=", StringComparison.Ordinal)
                && !p.StartsWith("Parameters:dataprotection-blob-uri=", StringComparison.Ordinal))
            .ToList();
        parameters.Add($"Parameters:api-image-tag={Tag}");
        if (keyStoreParameter is not null)
        {
            parameters.Add(keyStoreParameter);
        }

        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            .. parameters,
        ]);
        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));
    }

    private async Task<string> ReadApiBicepAsync() =>
        Regex.Replace(await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep")), @"\s+", " ");

    [Fact]
    public void DeployProdScript_PassesTheDataProtectionKeyStore()
    {
        Assert.Contains(
            AppHostPublishAutoMigrateTests.ProdDeployParameters,
            p => p.StartsWith("Parameters:dataprotection-blob-uri=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Publish_ApiGetsTheDataProtectionKeyStore()
    {
        await PublishAsync($"Parameters:dataprotection-blob-uri={KeyStore}");

        var api = await ReadApiBicepAsync();
        Assert.Contains("name: 'DataProtection__AzureBlobStorage__Uri' value: dataprotection_blob_uri_value", api);
        Assert.Single(Regex.Matches(api, "DataProtection__AzureBlobStorage__Uri"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
