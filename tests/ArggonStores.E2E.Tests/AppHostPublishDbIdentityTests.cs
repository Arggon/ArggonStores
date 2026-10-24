using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace ArggonStores.E2E.Tests;

// PR-B (follow-up to #910): in publish mode the API must log in to Postgres as its own
// non-admin identity (api-db-identity), and no Entra administrator may be generated for
// it. Only db-scripts keeps an admin assignment. Publishes the AppHost to bicep in a temp
// dir: no containers, no Azure calls, and --clear-cache so no deployment state is saved.
public sealed class AppHostPublishDbIdentityTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-publish-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Publish_ApiUsesNonAdminDbIdentity_AndOnlyDbScriptsIsPostgresAdmin()
    {
        await PublishAsync();

        // No admin (role) assignment on the server for the API or its old implicit identity.
        Assert.False(Directory.Exists(Path.Combine(_outputPath, "api-roles-postgres")));
        Assert.False(Directory.Exists(Path.Combine(_outputPath, "api-identity")));
        Assert.True(File.Exists(Path.Combine(_outputPath, "api-db-identity", "api-db-identity.bicep")));
        var adminFiles = Directory.GetFiles(_outputPath, "*.bicep", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("flexibleServers/administrators", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(_outputPath, f).Replace('\\', '/'))
            .ToList();
        Assert.Equal(["db-scripts-roles-postgres/db-scripts-roles-postgres.bicep"], adminFiles);

        // The API runs as api-db-identity, with its principal name as the Postgres Username.
        var api = await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep"));
        const string expectedConnection =
            "'${postgres_outputs_connectionstring};Database=stores;Username=${api_db_identity_outputs_principalname}'";
        foreach (var name in new[] { "ConnectionStrings__DefaultConnection", "ConnectionStrings__stores-db" })
        {
            Assert.Contains($"name: '{name}'\n              value: {expectedConnection}", api.ReplaceLineEndings("\n"));
        }
        Assert.Contains("value: api_db_identity_outputs_clientid", api);
        Assert.Contains("'${api_db_identity_outputs_id}': { }", api);
        Assert.DoesNotContain("Password", api.Split('\n').Where(l => l.Contains("ConnectionStrings__", StringComparison.Ordinal) || l.Contains("Database=stores", StringComparison.Ordinal)));
    }

    private async Task PublishAsync()
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            "Parameters:jwt-secret=x",
            "Parameters:seed-default-username=x",
            "Parameters:seed-default-password=x",
            "Parameters:seed-default-role=x",
            "Parameters:db-automigrate=false",
            "Parameters:db-seeddata=false",
            "Parameters:mercadopago-client-id=x",
            "Parameters:mercadopago-client-secret=x",
            "Parameters:mercadopago-redirect-uri=x",
            "Parameters:mercadopago-platform-access-token=x",
            "Parameters:mercadopago-global-fallback=false",
            "Parameters:mercadopago-webhook-secret=x",
            "Parameters:pos-origin=pos.example.test",
        ]);

        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
