using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;









public sealed class AppHostPublishDbIdentityTests : IDisposable
{
    private const string ExistingServer = "postgres-cl-arggonstores";

    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-db-identity-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Publish_ManagedServer_ApiUsesNonAdminDbIdentity_LegacyKeepsSoakAdmin()
    {
        var flat = await PublishAndReadApiAsync();

        AssertAdminSet();
        AssertApiIdentityAndConnection(flat);
        Assert.Contains("'${api_db_identity_outputs_id}': { }", flat);
        Assert.Contains("'${api_identity_outputs_id}': { }", flat);


        Assert.DoesNotContain("value: api_identity_outputs_clientid", flat);
        Assert.Contains("name: 'AZURE_CLIENT_ID' value: azure_client_id_value", flat);

        Assert.Contains("activeRevisionsMode: 'Single'", flat);
        Assert.DoesNotContain("label: 'rel'", flat);
    }

    [Fact]
    public async Task Publish_ExistingServer_ApiUsesNonAdminDbIdentity_LegacyKeepsSoakAdmin()
    {
        var flat = await PublishAndReadApiAsync($"Parameters:postgres-existing-server={ExistingServer}");

        AssertAdminSet();
        AssertApiIdentityAndConnection(flat);


        var postgres = await ReadFlatAsync("postgres", "postgres.bicep");
        Assert.Contains("resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' existing", postgres);
        Assert.Contains($"name: '{ExistingServer}'", postgres);
        Assert.Contains("resource api_identity_pg_admin_soak", postgres);
    }

    [Fact]
    public async Task Publish_WithoutExplicitClientId_UsesTheDbIdentityClientId()
    {
        var parameters = AppHostPublishAutoMigrateTests.ProdDeployParameters
            .Where(p => !p.StartsWith("Parameters:azure_client_id=", StringComparison.Ordinal))
            .ToArray();
        var flat = await PublishAsync(parameters);


        Assert.Contains("name: 'AZURE_CLIENT_ID' value: api_db_identity_outputs_clientid", flat);
        Assert.DoesNotContain("value: api_identity_outputs_clientid", flat);
        Assert.Single(Regex.Matches(flat, "name: 'AZURE_CLIENT_ID'"));
    }

    private void AssertAdminSet()
    {
        var adminFiles = Directory.GetFiles(_outputPath, "*.bicep", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("flexibleServers/administrators", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(_outputPath, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["db-scripts-roles-postgres/db-scripts-roles-postgres.bicep", "postgres/postgres.bicep"], adminFiles);

        Assert.False(Directory.Exists(Path.Combine(_outputPath, "api-roles-postgres")));
    }

    private static void AssertApiIdentityAndConnection(string flat)
    {
        const string expectedConnection =
            "'${postgres_outputs_connectionstring};Database=stores;Username=${api_db_identity_outputs_principalname}'";
        foreach (var name in new[] { "ConnectionStrings__DefaultConnection", "ConnectionStrings__stores-db" })
        {
            Assert.Contains($"name: '{name}' value: {expectedConnection}", flat);
        }

        Assert.Contains("value: azure_client_id_value", flat);
        Assert.Contains("name: 'Database__AutoMigrate' value: db_automigrate_value", flat);
        Assert.DoesNotContain("name: 'Database__AutoMigrate' value: 'true'", flat);
    }

    private async Task<string> PublishAndReadApiAsync(params string[] extra)
    {
        return await PublishAsync([.. AppHostPublishAutoMigrateTests.ProdDeployParameters, .. extra]);
    }

    private async Task<string> PublishAsync(string[] parameters)
    {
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
        Assert.True(File.Exists(Path.Combine(_outputPath, "api-db-identity", "api-db-identity.bicep")));
        Assert.True(File.Exists(Path.Combine(_outputPath, "api-identity", "api-identity.bicep")));
        return await ReadFlatAsync("api", "api.bicep");
    }

    private async Task<string> ReadFlatAsync(params string[] path)
    {
        var file = Path.Combine([_outputPath, .. path]);
        return Regex.Replace(await File.ReadAllTextAsync(file), @"\s+", " ");
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
