using Aspire.Hosting;
using System.Text.RegularExpressions;
using Aspire.Hosting.Testing;

namespace ArggonStores.E2E.Tests;

// PR-B (follow-up to #910): in publish mode the API must log in to Postgres as its own
// non-admin identity (api-db-identity), and no Entra administrator may be generated for
// it. Only db-scripts keeps an admin assignment. The old api-identity stays attached
// (no role) so a previous revision can still sign in. Publishes the AppHost to bicep in a temp
// dir: no containers, no Azure calls, and --clear-cache so no deployment state is saved.
public sealed class AppHostPublishDbIdentityTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-publish-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Publish_Default_ApiUsesNonAdminDbIdentity_SingleMode_NoPin()
    {
        await PublishAsync();
        var flat = await AssertIdentitiesAndAdminsAsync();

        // Normal publish (pin OFF, Reviewer M2): Single mode, latest revision 100%, no prb label.
        Assert.Contains("activeRevisionsMode: 'Single'", flat);
        Assert.DoesNotContain("activeRevisionsMode: 'Multiple'", flat);
        Assert.DoesNotContain("label: 'prb'", flat);
        Assert.DoesNotContain("revisionName:", flat);
    }

    [Fact]
    public async Task Publish_WithPrbPrevRevision_PinsOldRevision_NewAtZeroUnderPrb()
    {
        await PublishAsync("Parameters:api-prev-revision=api--prev");
        var flat = await AssertIdentitiesAndAdminsAsync();

        Assert.Contains("activeRevisionsMode: 'Multiple'", flat);
        Assert.Matches(@"traffic: \[ \{ revisionName: 'api--prev' weight: 100 \} \{ weight: 0 latestRevision: true label: 'prb' \} \]", flat);
    }

    // Shared by both paths: identities, admin set, connection, AutoMigrate wiring.
    private async Task<string> AssertIdentitiesAndAdminsAsync()
    {

        // No admin (role) assignment on the server for the API or its old identity.
        Assert.False(Directory.Exists(Path.Combine(_outputPath, "api-roles-postgres")));
        Assert.True(File.Exists(Path.Combine(_outputPath, "api-db-identity", "api-db-identity.bicep")));
        var adminFiles = Directory.GetFiles(_outputPath, "*.bicep", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("flexibleServers/administrators", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(_outputPath, f).Replace('\\', '/'))
            .ToList();
        // db-scripts keeps its admin; the old api-identity keeps its admin entry during the PR-B
        // soak (declared in postgres.bicep), and nothing else is an admin.
        Assert.Equal(
            ["db-scripts-roles-postgres/db-scripts-roles-postgres.bicep", "postgres/postgres.bicep"],
            adminFiles.Order(StringComparer.Ordinal));
        var pg = Regex.Replace(await File.ReadAllTextAsync(Path.Combine(_outputPath, "postgres", "postgres.bicep")), @"\s+", " ");
        Assert.Contains("name: api_identity_outputs_principalid", pg);
        Assert.Contains("principalName: api_identity_outputs_principalname", pg);
        Assert.DoesNotContain("api_db_identity", pg);

        // The API runs as api-db-identity, with its principal name as the Postgres Username.
        var api = await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep"));
        const string expectedConnection =
            "'${postgres_outputs_connectionstring};Database=stores;Username=${api_db_identity_outputs_principalname}'";
        // Indentation-independent: compare whitespace-collapsed bicep.
        var flat = Regex.Replace(api, @"\s+", " ");
        foreach (var name in new[] { "ConnectionStrings__DefaultConnection", "ConnectionStrings__stores-db" })
        {
            Assert.Contains($"name: '{name}' value: {expectedConnection}", flat);
        }
        Assert.Contains("value: api_db_identity_outputs_clientid", flat);
        Assert.Contains("'${api_db_identity_outputs_id}': { }", flat);

        // Rollback safety (DevOps on #945): the previous identity api-identity stays attached
        // to the container app, so an older revision can still sign in. It is declared, but
        // has no Postgres admin assignment (checked above: no api-identity-roles-* output).
        Assert.True(File.Exists(Path.Combine(_outputPath, "api-identity", "api-identity.bicep")));
        Assert.Contains("'${api_identity_outputs_id}': { }", flat);
        Assert.False(Directory.Exists(Path.Combine(_outputPath, "api-identity-roles-postgres")));
        Assert.DoesNotContain("value: api_identity_outputs_clientid", flat);

        // AutoMigrate stays parameter-driven (prod passes db-automigrate=false, #734); the new
        // identity can't run DDL anyway. The runbook gate checks the live value is false.
        Assert.Matches(@"name: 'Database__AutoMigrate' value: db_automigrate_value", flat);
        Assert.DoesNotContain("name: 'Database__AutoMigrate' value: 'true'", flat);
        return flat;
    }

    private async Task PublishAsync(params string[] extraArgs)
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            .. extraArgs,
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
