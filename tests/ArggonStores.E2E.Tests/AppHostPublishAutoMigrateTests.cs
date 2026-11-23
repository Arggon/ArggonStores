using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;









public sealed class AppHostPublishAutoMigrateTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-automigrate-" + Guid.NewGuid().ToString("N"));






    private static readonly Regex ParameterAssignment =
        new(@"(?:^|[\s""])Parameters__(?<key>[A-Za-z0-9_-]+)=(?:""(?<val>[^""]*)""|(?<val>[^\s""]+))");


    internal static readonly string[] ProdDeployParameters = ParseDeployProdParameters();

    private static string FindDeployProdScript()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "scripts", "deploy", "deploy-prod.sh");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        throw new FileNotFoundException("scripts/deploy/deploy-prod.sh not found above " + AppContext.BaseDirectory);
    }

    private static string[] ParseDeployProdParameters()
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(FindDeployProdScript()))
        {
            var code = line.TrimStart();
            if (code.StartsWith('#') || code.Contains("echo ") || code.Contains("tax_param") || code.Contains("cors_param") || code.Contains("domain_param") || code.Contains("rollout_param") || code.Contains("postgres_param"))
            {
                continue;
            }
            foreach (Match m in ParameterAssignment.Matches(line))
            {
                var value = m.Groups["val"].Value;
                if (value.Contains('$'))
                {
                    value = m.Groups["key"].Value == "pos_origin" ? "pos.example.test" : "x";
                }

                parameters[m.Groups["key"].Value] = value;
            }
        }
        return parameters.Select(kv => $"Parameters:{kv.Key}={kv.Value}").ToArray();
    }

    [Fact]
    public void DeployProdScript_PassesDbFlagsAsFalse()
    {

        Assert.Contains("Parameters:db_automigrate=false", ProdDeployParameters);
        Assert.Contains("Parameters:db_seeddata=false", ProdDeployParameters);
    }

    [Fact]
    public async Task ProdDeployParameters_ResolveDbAutoMigrateToFalse()
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            ["--operation", "publish", "--clear-cache", "true", .. ProdDeployParameters]);
        await using var app = await appHost.BuildAsync();

        var model = app.Services.GetRequiredService<DistributedApplicationModel>();
        var autoMigrate = model.Resources.OfType<ParameterResource>().Single(p => p.Name == "db-automigrate");
        var seedData = model.Resources.OfType<ParameterResource>().Single(p => p.Name == "db-seeddata");

        Assert.Equal("false", await autoMigrate.GetValueAsync(CancellationToken.None));
        Assert.Equal("false", await seedData.GetValueAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Publish_ApiDatabaseAutoMigrate_ComesOnlyFromDbAutoMigrateParameter()
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            .. ProdDeployParameters,
        ]);
        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));

        var flat = Regex.Replace(
            await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep")), @"\s+", " ");
        Assert.Contains("name: 'Database__AutoMigrate' value: db_automigrate_value", flat);
        Assert.Single(Regex.Matches(flat, "Database__AutoMigrate"));
        Assert.Contains("name: 'Database__SeedData' value: db_seeddata_value", flat);

        Assert.DoesNotMatch(@"Database__(AutoMigrate|SeedData)' value: '?true", flat);
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
