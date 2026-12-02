using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

public sealed class AppHostPublishPrebuiltImagesTests : IDisposable
{
    private const string Tag = "sha-0123456789abcdef0123456789abcdef01234567";
    private const string ApiImage = $"ghcr.io/arggon/arggonstores-api:{Tag}";
    private const string DbScriptsImage = $"ghcr.io/arggon/arggonstores-db-scripts:{Tag}";

    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-images-" + Guid.NewGuid().ToString("N"));

    private static string[] DeployParameters(string? imageTagParameter)
    {
        var parameters = AppHostPublishAutoMigrateTests.ProdDeployParameters
            .Where(p => !p.StartsWith("Parameters:api-image-tag=", StringComparison.Ordinal))
            .ToList();
        if (imageTagParameter is not null)
        {
            parameters.Add(imageTagParameter);
        }
        return [.. parameters];
    }

    private async Task PublishAsync(string? imageTagParameter)
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            .. DeployParameters(imageTagParameter),
        ]);
        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));
    }

    private async Task<string> ReadBicepAsync(params string[] path) =>
        Regex.Replace(await File.ReadAllTextAsync(Path.Combine([_outputPath, .. path])), @"\s+", " ");

    [Fact]
    public async Task Publish_DeploysApiAndDbScriptsFromThePrebuiltImages()
    {
        await PublishAsync($"Parameters:api-image-tag={Tag}");

        var api = await ReadBicepAsync("api", "api.bicep");
        Assert.Contains($"image: '{ApiImage}'", api);
        Assert.Contains("targetPort: 8080", api);

        var dbScripts = await ReadBicepAsync("db-scripts", "db-scripts.bicep");
        Assert.Contains($"image: '{DbScriptsImage}'", dbScripts);
    }

    [Fact]
    public void Publish_IsGivenTheImageTagByTheDeployScript()
    {
        var script = AppHostPublishAutoMigrateTests.ProdDeployParameters;

        Assert.Contains(script, p => p.StartsWith("Parameters:api-image-tag=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Publish_WithoutImageTag_FailsBeforePublishing()
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => PublishAsync(null));

        var inner = ex is AggregateException agg ? agg.Flatten().InnerExceptions.First() : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }
        Assert.IsType<InvalidOperationException>(inner);
        Assert.Contains("api-image-tag", inner.Message);
        Assert.False(File.Exists(Path.Combine(_outputPath, "api", "api.bicep")));
    }

    [Theory]
    [InlineData("sha:with spaces")]
    [InlineData("-leading")]
    [InlineData("tag/with/slash")]
    public async Task Publish_WithMalformedImageTag_FailsBeforePublishing(string bad)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => PublishAsync($"Parameters:api-image-tag={bad}"));

        var inner = ex is AggregateException agg ? agg.Flatten().InnerExceptions.First() : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }
        Assert.IsType<InvalidOperationException>(inner);
        Assert.Contains("api-image-tag", inner.Message);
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
