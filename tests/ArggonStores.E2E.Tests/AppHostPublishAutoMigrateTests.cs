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

    // The same parameter keys deploy-prod.sh exports, as configuration keys
    // (env Parameters__x_y -> config Parameters:x_y). Values are dummies except the DB flags.
    private static readonly string[] ProdDeployParameters =
    [
        "Parameters:jwt_secret=x",
        "Parameters:seed_default_username=x",
        "Parameters:seed_default_password=x",
        "Parameters:seed_default_role=x",
        "Parameters:db_automigrate=false",
        "Parameters:db_seeddata=false",
        "Parameters:mercadopago_client_id=x",
        "Parameters:mercadopago_client_secret=x",
        "Parameters:mercadopago_redirect_uri=x",
        "Parameters:mercadopago_platform_access_token=x",
        "Parameters:mercadopago_global_fallback=false",
        "Parameters:mercadopago_webhook_secret=x",
        "Parameters:pos_origin=pos.example.test",
    ];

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
