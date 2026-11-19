using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

// PR-B (follow-up to #910): in publish mode the API logs in to Postgres as its own non-admin
// identity (api-db-identity, Username = its principal name, no password) and no Entra
// administrator is generated for it. Only db-scripts keeps an admin assignment, plus the
// explicit legacy `api-identity` soak entry the rollback needs. The legacy identity also stays
// attached to the container app so a previous revision can still get tokens. Holds for a managed
// server and for the ADR-0013 existing production server (PublishAsExisting). Publishes the
// AppHost to bicep in a temp dir: no containers and no Azure calls, with --clear-cache so no
// deployment state is saved.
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
        // The AppHost-created legacy identity is attached for rollback, never selected as the app
        // identity: the explicit variable-group clientId wins and Aspire's auto duplicate is gone.
        Assert.DoesNotContain("value: api_identity_outputs_clientid", flat);
        Assert.Contains("name: 'AZURE_CLIENT_ID' value: azure_client_id_value", flat);
        // Default publish stays Single mode with no rollout pin (the `rel` mode is opt-in).
        Assert.Contains("activeRevisionsMode: 'Single'", flat);
        Assert.DoesNotContain("label: 'rel'", flat);
    }

    [Fact]
    public async Task Publish_ExistingServer_ApiUsesNonAdminDbIdentity_LegacyKeepsSoakAdmin()
    {
        var flat = await PublishAndReadApiAsync($"Parameters:postgres-existing-server={ExistingServer}");

        AssertAdminSet();
        AssertApiIdentityAndConnection(flat);
        // The administrator resources are emitted against the existing server (ADR-0013), so every
        // deploy re-asserts the legacy soak entry; the API itself never gets one.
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

        // Exactly one AZURE_CLIENT_ID, and it is the non-admin DB identity (not the legacy one).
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
        // No generated default administrator for the API identity (ClearDefaultRoleAssignments).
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
