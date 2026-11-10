using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// task-release-merchant-agreement-draft-gate (release plan O6 / G-7): prod self-signup stays
/// CLOSED through the default-off <c>MerchantAgreement:Published</c> gate (formerly
/// <c>MerchantAgreement:SelfSignupEnabled</c>) until a lawyer reviews the Terms and DPA. Pins
/// gate off (default, no config key) and gate on, over HTTP. The acceptance endpoint's side of
/// the same switch is pinned in <c>AgreementAcceptanceGateTests</c>.
/// </summary>
public class SelfSignupGateTests : IClassFixture<PostgreSqlDatabaseFixture<SelfSignupGateTests>>
{
    private readonly PostgreSqlDatabaseFixture<SelfSignupGateTests> _fixture;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SelfSignupGateTests(PostgreSqlDatabaseFixture<SelfSignupGateTests> fixture)
    {
        _fixture = fixture;
    }

    private static CreateStoreDto ValidRequest(string subdomain) => new()
    {
        Name = "Gate Test Store",
        Address = "Test St 123",
        Subdomain = subdomain,
        Email = "store@example.com",
        Phone = "+54 11 5555-1234",
        OwnerUsername = $"owner_{subdomain}",
        OwnerPassword = "RegisterPass123!",
        AcceptTerms = true,
        AcceptDpa = true,
    };

    private static async Task<(int Stores, int Users, int Acceptances)> CountRowsAsync(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ArggonStores.Infrastructure.Data.PosDbContext>();
        return (
            await context.Stores.IgnoreQueryFilters().CountAsync(),
            await context.Users.IgnoreQueryFilters().CountAsync(),
            await context.MerchantAgreementAcceptances.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task Register_GateOffByDefault_Returns400SelfSignupClosed_AndWritesNothing()
    {
        await _fixture.ResetDatabaseAsync();
        // No MerchantAgreement:Published key at all: the shipped default.
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        var before = await CountRowsAsync(factory);

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("gateoffstore"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(MerchantAgreementErrorCodes.SelfSignupClosed, doc.RootElement.GetProperty(CartErrorCodes.CodeKey).GetString());
        Assert.Contains("borradores no vigentes", doc.RootElement.GetProperty("detail").GetString());
        Assert.Equal(before, await CountRowsAsync(factory));
    }

    [Fact]
    public async Task Register_GateExplicitlyFalse_Returns400SelfSignupClosed()
    {
        await _fixture.ResetDatabaseAsync();
        using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?> { ["MerchantAgreement:Published"] = "false" });
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("gatefalsestore"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(MerchantAgreementErrorCodes.SelfSignupClosed, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Register_GateOff_DoesNotRevealExistingSubdomain()
    {
        await _fixture.ResetDatabaseAsync();
        using (var open = new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig))
        using (var openClient = open.CreateClient())
        {
            var created = await openClient.PostAsJsonAsync("/api/stores/register", ValidRequest("takenstore"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("takenstore"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(MerchantAgreementErrorCodes.SelfSignupClosed, body);
        Assert.DoesNotContain("already exists", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Register_GateOn_Returns201_AndRecordsBothAcceptances()
    {
        await _fixture.ResetDatabaseAsync();
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig);
        using var client = factory.CreateClient();
        var before = await CountRowsAsync(factory);

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("gateonstore"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<RegisterStoreResponseDto>(JsonOptions);
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result!.StoreId);
        var after = await CountRowsAsync(factory);
        Assert.Equal(before.Stores + 1, after.Stores);
        Assert.Equal(before.Users + 1, after.Users);
        Assert.Equal(before.Acceptances + 2, after.Acceptances);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public async Task AgreementVersions_ReportsSelfSignupOpen_FromTheGate(string? configValue, bool expected)
    {
        await _fixture.ResetDatabaseAsync();
        var extra = configValue is null
            ? null
            : new Dictionary<string, string?> { ["MerchantAgreement:Published"] = configValue };
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, extra);
        using var client = factory.CreateClient();

        var versions = await client.GetFromJsonAsync<MerchantAgreementCurrentVersionsDto>(
            "/api/stores/agreement-versions?locale=es-AR", JsonOptions);

        Assert.NotNull(versions);
        Assert.Equal(expected, versions!.SelfSignupOpen);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public async Task AgreementVersions_WireFormat_SelfSignupOpenIsRawCamelCaseJsonBool(string? configValue, bool expected)
    {
        await _fixture.ResetDatabaseAsync();
        var extra = configValue is null
            ? null
            : new Dictionary<string, string?> { ["MerchantAgreement:Published"] = configValue };
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, extra);
        using var client = factory.CreateClient();

        var body = await client.GetStringAsync("/api/stores/agreement-versions?locale=es-AR");

        // Raw contract (Reviewer Low on #1299): the property is camelCase `selfSignupOpen` and a
        // JSON true/false, never a string, so the runbook read-back and older clients agree.
        using var doc = JsonDocument.Parse(body);
        Assert.True(doc.RootElement.TryGetProperty("selfSignupOpen", out var open), body);
        Assert.Equal(expected ? JsonValueKind.True : JsonValueKind.False, open.ValueKind);
        Assert.False(doc.RootElement.TryGetProperty("SelfSignupOpen", out _));
    }

    [Fact]
    public async Task LegacySelfSignupEnabledKey_NoLongerOpensAnything()
    {
        await _fixture.ResetDatabaseAsync();
        // The pre-rename key is not read: setting it must not open signup (fail-closed).
        using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?> { ["MerchantAgreement:SelfSignupEnabled"] = "true" });
        using var client = factory.CreateClient();
        var before = await CountRowsAsync(factory);

        var response = await client.PostAsJsonAsync("/api/stores/register", ValidRequest("legacykeystore"));
        var versions = await client.GetFromJsonAsync<MerchantAgreementCurrentVersionsDto>(
            "/api/stores/agreement-versions?locale=es-AR", JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(MerchantAgreementErrorCodes.SelfSignupClosed, await response.Content.ReadAsStringAsync());
        Assert.False(versions!.SelfSignupOpen);
        Assert.Equal(before, await CountRowsAsync(factory));
    }
}

/// <summary>
/// Committed config never opens the gate: prod (and every other shipped environment file)
/// leaves <c>MerchantAgreement:Published</c> off, and no IaC / AppHost sets it (nor the legacy
/// <c>SelfSignupEnabled</c> key).
/// </summary>
public class SelfSignupGateConfigTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    public static TheoryData<string> AppSettingsFiles()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api"), "appsettings*.json"))
            data.Add(Path.GetFileName(f));
        return data;
    }

    [Theory]
    [MemberData(nameof(AppSettingsFiles))]
    public void ShippedAppSettings_LeaveSelfSignupGateOff(string fileName)
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepoRoot, "src", "api", "ArggonStores.Api", fileName), optional: false)
            .Build();

        Assert.False(config.GetValue<bool>("MerchantAgreement:Published"));
        Assert.Null(config["MerchantAgreement:SelfSignupEnabled"]);
    }

    [Fact]
    public void InfraAndAppHost_DoNotSetSelfSignupGate()
    {
        // Renamed key (MerchantAgreement:Published) plus the legacy key; the scan's scope is
        // unchanged from #1299 (its widening lands on the #1299 head).
        var tokens = new[] { "MerchantAgreement__Published", "MerchantAgreement:Published", "SelfSignupEnabled" };
        var roots = new[] { "infra", "aspire" }
            .Select(r => Path.Combine(RepoRoot, r))
            .Where(Directory.Exists);
        var offenders = roots
            .SelectMany(r => Directory.EnumerateFiles(r, "*", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f =>
            {
                var text = File.ReadAllText(f);
                return tokens.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));
            })
            .ToList();

        Assert.Empty(offenders);
    }
}
