using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;

// Zero-percent API rollout (docs/runbooks/public-origin.md "Zero-percent API rollout"):
// deploy-prod.sh passes Parameters:api-previous-revision only when API_REVISION_ROLLOUT=labeled. The
// published api.bicep must then put Container App api in Multiple revision mode with a traffic split
// that keeps that revision at 100% and gives the new (latest) revision 0% behind the `rel` label,
// while the ingress (external, customDomains) stays as it was. Unset = Single mode and no traffic
// block, as before. An invalid revision name fails before publishing. Publishes to bicep in a temp
// dir: no containers, no Azure.
public sealed class AppHostPublishApiZeroPercentRolloutTests : IDisposable
{
    private const string PreviousRevision = "api--0000042";
    private const string ReleaseCommit = "0123456789abcdef0123456789abcdef01234567";

    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-rollout-" + Guid.NewGuid().ToString("N"));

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
    public async Task Publish_WithPreviousRevision_SplitsTrafficZeroPercentToTheLabeledNewRevision()
    {
        var flat = await PublishApiBicepAsync($"Parameters:api-previous-revision={PreviousRevision}");

        Assert.Contains("activeRevisionsMode: 'Multiple'", flat);
        Assert.DoesNotContain("activeRevisionsMode: 'Single'", flat);
        Assert.Contains("param api_previous_revision string", flat);
        Assert.Contains("traffic: [ { revisionName: api_previous_revision weight: 100 } { weight: 0 latestRevision: true label: 'rel' } ]", flat);
        // Ingress itself is unchanged: external, so the default FQDN (and webhooks) keep serving.
        Assert.Contains("external: true", flat);
        Assert.DoesNotContain("customDomains", flat);
    }

    [Fact]
    public async Task Publish_WithReleaseCommit_RecordsItOnTheRevisionAsEnv()
    {
        // #1280 S7: the pipeline cutover reads ARGGON_RELEASE_COMMIT from the held revision.
        var flat = await PublishApiBicepAsync(
            $"Parameters:api-previous-revision={PreviousRevision}",
            $"Parameters:api-release-commit={ReleaseCommit}");

        Assert.Contains("param api_release_commit", flat);
        Assert.Matches(@"name: 'ARGGON_RELEASE_COMMIT' value: api_release_commit\w*", flat);
    }

    [Theory]
    [InlineData("Parameters:api-release-commit=0123456789ABCDEF0123456789ABCDEF01234567")]
    [InlineData("Parameters:api-release-commit=abc123")]
    [InlineData("Parameters:api-release-commit=0123456789abcdef0123456789abcdef01234567' }")]
    public async Task InvalidReleaseCommit_FailsBeforePublishing(string config)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(
            () => PublishApiBicepAsync($"Parameters:api-previous-revision={PreviousRevision}", config));

        var inner = ex is AggregateException agg ? agg.Flatten().InnerExceptions.First() : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }
        Assert.IsType<InvalidOperationException>(inner);
        Assert.Contains("api-release-commit", inner.Message);
        Assert.False(File.Exists(Path.Combine(_outputPath, "api", "api.bicep")));
    }

    [Fact]
    public async Task Publish_WithPreviousRevisionAndCustomDomain_KeepsTheBinding()
    {
        var flat = await PublishApiBicepAsync(
            $"Parameters:api-previous-revision={PreviousRevision}",
            "Parameters:api-custom-domain=api.arggonstores.com",
            "Parameters:api-custom-domain-certificate=api.arggonstores.com-acaenvzt-261110024134");

        Assert.Contains("activeRevisionsMode: 'Multiple'", flat);
        Assert.Contains("{ weight: 0 latestRevision: true label: 'rel' }", flat);
        // #1268: every deploy must re-declare the binding, or aspire deploy removes it.
        Assert.Contains("customDomains: [ { name: api_custom_domain", flat);
        Assert.Contains("/managedCertificates/${api_custom_domain_certificate}", flat);
        Assert.Contains("name: 'ARGGONSTORES_API_BASE_URL' value: 'https://api.arggonstores.com'", flat);
    }

    [Fact]
    public async Task Publish_WithoutPreviousRevision_IsSingleModeWithNoTrafficBlock()
    {
        var flat = await PublishApiBicepAsync(
            "Parameters:api-custom-domain=api.arggonstores.com",
            "Parameters:api-custom-domain-certificate=api.arggonstores.com-acaenvzt-261110024134");

        Assert.Contains("activeRevisionsMode: 'Single'", flat);
        Assert.DoesNotContain("Multiple", flat);
        Assert.DoesNotContain("traffic:", flat);
        Assert.DoesNotContain("api_previous_revision", flat);
        Assert.DoesNotContain("label: 'rel'", flat);
        Assert.DoesNotContain("ARGGON_RELEASE_COMMIT", flat);
        Assert.Contains("customDomains: [ { name: api_custom_domain", flat);
    }

    [Theory]
    [InlineData("Parameters:api-previous-revision=API--0000042")]
    [InlineData("Parameters:api-previous-revision=web--0000042")]
    [InlineData("Parameters:api-previous-revision=api--")]
    [InlineData("Parameters:api-previous-revision=api--x' }]")]
    [InlineData("Parameters:api-previous-revision=api--abc-")]
    public async Task InvalidPreviousRevision_FailsBeforePublishing(string config)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => PublishApiBicepAsync(config));

        var inner = ex is AggregateException agg ? agg.Flatten().InnerExceptions.First() : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }
        Assert.IsType<InvalidOperationException>(inner);
        Assert.Contains("api-previous-revision", inner.Message);
        Assert.False(File.Exists(Path.Combine(_outputPath, "api", "api.bicep")));
    }

    [Fact]
    public async Task Publish_ContainerAppApiVersion_EqualsTheRolloutHelpersPinnedAcaApiVersion()
    {
        // Architect R1 (#1296, H6 tripwire): drop-entry GETs and PATCHes Container App api with az rest
        // at ACA_API_VERSION (scripts/deploy/api-revision-rollout.sh). It must be the api-version the
        // deploy Bicep uses for Microsoft.App/containerApps, so any drift (package bump or not) fails here.
        var flat = await PublishApiBicepAsync($"Parameters:api-previous-revision={PreviousRevision}");
        var generated = Regex.Matches(flat, @"'Microsoft\.App/containerApps@([0-9a-z-]+)'")
            .Select(m => m.Groups[1].Value).Distinct().ToList();

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "scripts", "deploy", "api-revision-rollout.sh")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        var helper = await File.ReadAllTextAsync(Path.Combine(dir.FullName, "scripts", "deploy", "api-revision-rollout.sh"));
        var pinned = Regex.Match(helper, @"^ACA_API_VERSION=([0-9a-z-]+)\r?$", RegexOptions.Multiline);

        Assert.True(pinned.Success, "ACA_API_VERSION not found in api-revision-rollout.sh");
        Assert.Equal([pinned.Groups[1].Value], generated);
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
