using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

// Prod auto-migrate stays off (#734, D1 pre-check): the live prod app ran with
// Database__AutoMigrate=true because master's deploy-prod.sh still passed
// db_automigrate=true. The prod deploy config must (1) wire the API's
// Database__AutoMigrate env var only to the db-automigrate parameter, and (2) resolve
// that parameter to false from the exact keys scripts/deploy/deploy-prod.sh exports
// (Parameters__db_automigrate=false, underscore form). scripts/tests/apply-migrations.test.sh
// asserts the script side (what deploy-prod.sh hands to `aspire deploy`).
// Publishes to bicep in a temp dir: no containers, no Azure, --clear-cache so no state is saved.
public sealed class AppHostPublishAutoMigrateTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-automigrate-" + Guid.NewGuid().ToString("N"));

    // The Parameters__ keys scripts/deploy/deploy-prod.sh hands to `aspire deploy`, parsed from
    // the script itself so this list can't drift from it (env Parameters__x_y -> config
    // Parameters:x_y). Literal values (db_automigrate=false, db_seeddata=false, ...) are kept as
    // written; values taken from secrets/env ($VAR) become dummies. The echo/tax_param/cors_param/domain_param/rollout_param lines are
    // optional, computed parameters and are skipped.
    private static readonly Regex ParameterAssignment =
        new(@"(?:^|[\s""])Parameters__(?<key>[A-Za-z0-9_-]+)=(?:""(?<val>[^""]*)""|(?<val>[^\s""]+))");

    // Declared after ParameterAssignment: static initializers run in textual order.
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
                // Later assignments win, matching the inline `env ... aspire deploy` override.
                parameters[m.Groups["key"].Value] = value;
            }
        }
        return parameters.Select(kv => $"Parameters:{kv.Key}={kv.Value}").ToArray();
    }

    [Fact]
    public void DeployProdScript_PassesDbFlagsAsFalse()
    {
        // Guards the parser: these keys must be found in deploy-prod.sh at all.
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
        // No literal true baked into the template for either flag.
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
