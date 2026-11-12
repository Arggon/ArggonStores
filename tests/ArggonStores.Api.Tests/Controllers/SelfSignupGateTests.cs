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
using Microsoft.Extensions.Logging;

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
        Assert.Equal(MerchantAgreementErrorCodes.SelfSignupClosedDetailEn, doc.RootElement.GetProperty(MerchantAgreementErrorCodes.DetailEnKey).GetString());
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
    [InlineData("False", false)]
    [InlineData("FALSE", false)]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("TRUE", true)]
    [InlineData(" true ", true)]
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

    /// <summary>
    /// Security P2-1: a present-but-non-boolean value (empty is NOT absent) must stop the host
    /// at startup, never serve 500s on every store / public-store / storefront request. The error
    /// names the key and does not echo the configured value or any other config.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("yes")]
    [InlineData("on")]
    [InlineData("\"true\"")]
    [InlineData(MalformedSentinel)]
    public void Startup_MalformedPublished_FailsStartup_WithClearKeyOnlyError(string configValue)
    {
        using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?> { ["MerchantAgreement:Published"] = configValue });

        var thrown = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var validation = FindOptionsValidationException(thrown);
        Assert.NotNull(validation);
        Assert.Equal(typeof(ArggonStores.Domain.Configuration.MerchantAgreementOptions), validation!.OptionsType);
        var message = validation.Message;
        Assert.Contains("MerchantAgreement:Published", message);
        Assert.Contains("MerchantAgreement__Published", message);
        Assert.Contains("not the same as absent", message);
        Assert.DoesNotContain(MalformedSentinel, message);
        Assert.DoesNotContain("Failed to convert", message);
        Assert.DoesNotContain(_fixture.ConnectionString, message);
        Assert.DoesNotContain("SuperSecret", message);
    }

    private const string MalformedSentinel = "garbage-Sentinel-7f3a";

    private static Microsoft.Extensions.Options.OptionsValidationException? FindOptionsValidationException(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is Microsoft.Extensions.Options.OptionsValidationException ove)
                return ove;
            if (ex is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions)
                {
                    var found = FindOptionsValidationException(inner);
                    if (found is not null)
                        return found;
                }
                return null;
            }
            ex = ex.InnerException;
        }
        return null;
    }
}

/// <summary>
/// Unit-level pins for <see cref="ArggonStores.Api.Options.MerchantAgreementOptionsRegistration"/>
/// (Security P2-1): the bool is validated at startup (ValidateOnStart), absent binds to false.
/// </summary>
public class MerchantAgreementOptionsRegistrationTests
{
    private static ServiceProvider BuildProvider(string? published, bool present = true)
    {
        var values = new Dictionary<string, string?> { ["MerchantAgreement:TermsVersion"] = "t-1" };
        if (present)
            values["MerchantAgreement:Published"] = published;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        ArggonStores.Api.Options.MerchantAgreementOptionsRegistration.AddMerchantAgreementOptions(services, configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Absent_BindsClosed_AndPassesStartupValidation()
    {
        using var provider = BuildProvider(null, present: false);

        provider.GetRequiredService<Microsoft.Extensions.Options.IStartupValidator>().Validate();
        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ArggonStores.Domain.Configuration.MerchantAgreementOptions>>().Value;

        Assert.False(options.Published);
        Assert.Equal("t-1", options.TermsVersion);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    [InlineData("False", false)]
    public void BooleanValues_AnyCase_Bind(string value, bool expected)
    {
        using var provider = BuildProvider(value);

        provider.GetRequiredService<Microsoft.Extensions.Options.IStartupValidator>().Validate();

        Assert.Equal(expected, provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ArggonStores.Domain.Configuration.MerchantAgreementOptions>>().Value.Published);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("garbage-Sentinel-7f3a")]
    public void MalformedValues_FailStartupValidation_NamingOnlyTheKey(string value)
    {
        using var provider = BuildProvider(value);

        var ex = Assert.ThrowsAny<Exception>(
            () => provider.GetRequiredService<Microsoft.Extensions.Options.IStartupValidator>().Validate());

        var validation = ex as Microsoft.Extensions.Options.OptionsValidationException
            ?? (ex as AggregateException)?.InnerExceptions.OfType<Microsoft.Extensions.Options.OptionsValidationException>().FirstOrDefault();
        Assert.NotNull(validation);
        Assert.Equal(
            ArggonStores.Api.Options.MerchantAgreementOptionsRegistration.InvalidPublishedMessage,
            Assert.Single(validation!.Failures));
        Assert.DoesNotContain("garbage", validation.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("t-1", validation.Message);
    }
}

/// <summary>
/// Architect (#1305 review): a present legacy <c>MerchantAgreement:SelfSignupEnabled</c> key logs one
/// startup Warning that names the key and never the value; an absent key logs nothing.
/// </summary>
public class LegacySelfSignupKeyWarningTests
{
    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    private static IConfiguration Section(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build().GetSection("MerchantAgreement");

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("")]
    [InlineData("legacy-Sentinel-9c1e")]
    public async Task LegacyKeyPresent_LogsOneWarning_NamingOnlyTheKey(string value)
    {
        var logger = new ListLogger<ArggonStores.Api.Options.LegacySelfSignupKeyWarning>();
        var warning = new ArggonStores.Api.Options.LegacySelfSignupKeyWarning(
            Section(new() { ["MerchantAgreement:SelfSignupEnabled"] = value, ["MerchantAgreement:Published"] = "false" }),
            logger);

        await warning.StartAsync(CancellationToken.None);

        var (level, message) = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains("MerchantAgreement:SelfSignupEnabled", message);
        Assert.Contains("MerchantAgreement__SelfSignupEnabled", message);
        Assert.Contains("MerchantAgreement:Published", message);
        Assert.DoesNotContain("Sentinel", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("true", message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LegacyKeyAbsent_LogsNothing()
    {
        var logger = new ListLogger<ArggonStores.Api.Options.LegacySelfSignupKeyWarning>();
        var warning = new ArggonStores.Api.Options.LegacySelfSignupKeyWarning(
            Section(new() { ["MerchantAgreement:Published"] = "true" }), logger);

        await warning.StartAsync(CancellationToken.None);

        Assert.Empty(logger.Entries);
    }

    [Fact]
    public void AddMerchantAgreementOptions_RegistersTheWarning()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        ArggonStores.Api.Options.MerchantAgreementOptionsRegistration.AddMerchantAgreementOptions(services, configuration);
        using var provider = services.BuildServiceProvider();

        Assert.Contains(
            provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>(),
            s => s is ArggonStores.Api.Options.LegacySelfSignupKeyWarning);
    }
}

/// <summary>
/// Committed config never opens the gate: prod (and every other shipped environment file)
/// leaves <c>MerchantAgreement:Published</c> off, and no IaC, AppHost, script, pipeline,
/// workflow or launchSettings file sets it, nor the legacy <c>SelfSignupEnabled</c> key (Security P3-2).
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

        // Absent (closed) or exactly false. Empty or malformed would fail startup (P2-1); true opens the gate.
        var raw = config["MerchantAgreement:Published"];
        Assert.True(
            raw is null || (bool.TryParse(raw, out var enabled) && !enabled),
            $"{fileName} must leave MerchantAgreement:Published absent or false.");
        Assert.Null(config["MerchantAgreement:SelfSignupEnabled"]);
    }

    /// <summary>
    /// Matches a line that <em>sets</em> a gate key, not one that merely mentions or reads it
    /// (Reviewer M-A, M-B, L1, L2; Security P2/P3, P3-1). KEY = <c>MerchantAgreement:Published</c> or the legacy
    /// <c>MerchantAgreement:SelfSignupEnabled</c> (#1299; no longer read, but still must not be set),
    /// in its <c>:</c> or <c>__</c> form, any case. Each alternative has a must-match case only it catches:
    /// <list type="number">
    /// <item>KEY followed by <c>=</c> or <c>:</c>: env/CLI <c>KEY=</c>, <c>--set-env-vars KEY=</c>,
    /// YAML <c>KEY: v</c>, JSON <c>"KEY": v</c>, one-line <c>{"KEY": true}</c>, and a bash
    /// assign-default <c>${KEY:=true}</c> / <c>${KEY=true}</c>; not a shell read-with-default
    /// <c>${KEY:-false}</c> (Security P3-B, Reviewer L2);</item>
    /// <item><c>WithEnvironment("KEY", v)</c> / <c>SetEnvironmentVariable("KEY", v)</c> (Aspire AppHost,
    /// PowerShell, C#), including a verbatim or interpolated quote (<c>@"KEY"</c>, <c>$"KEY"</c>).
    /// A bare quoted <c>"KEY",</c> is not enough, so jq <c>IN("KEY", ...)</c> lists pass;</item>
    /// <item>an indexer assignment <c>X["KEY"] = v</c> (<c>Configuration[...]</c>,
    /// <c>context.EnvironmentVariables[...]</c>); a read or <c>==</c> comparison passes;</item>
    /// <item>a space-separated switch <c>--KEY true|false|$var</c>;</item>
    /// <item>an env-list entry <c>name: KEY</c> / <c>"name": "KEY"</c>;</item>
    /// <item>one-line nested <c>MerchantAgreement: { Published|SelfSignupEnabled: v }</c> (first key);</item>
    /// <item>a quoted nested <c>"SelfSignupEnabled":</c> at the start of a line (multi-line JSON);</item>
    /// <item>an unquoted nested <c>SelfSignupEnabled: v</c> YAML line with no trailing <c>,</c> <c>;</c>
    /// <c>)</c>, so a C# named argument <c>selfSignupEnabled: false,</c> / <c>...);</c> passes;</item>
    /// <item>a nested <c>SelfSignupEnabled:</c> anywhere inside a one-line <c>{ ... }</c> with no
    /// parentheses in between, so <c>Run(store, selfSignupEnabled: false)</c> passes;</item>
    /// <item><c>new KeyValuePair&lt;…&gt;("KEY", v)</c> (Security P3-1);</item>
    /// <item>a collection or dictionary initializer <c>{ "KEY", v }</c> (Security P3-1).</item>
    /// </list>
    /// A bare nested <c>Published:</c> is too common a word to flag on its own; alternative 6 covers the
    /// one-line form under <c>MerchantAgreement</c>, and <see cref="GateSettingLines"/> also flags a
    /// <c>Published</c> key on its own line under a multi-line <c>MerchantAgreement</c> YAML/JSON
    /// block (Reviewer L1). Same approach as #1303's <c>gate_pat</c> in
    /// <c>scripts/tests/deploy-gates-yaml.test.sh</c>.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex GateKey = new(
        @"merchantagreement(?::|__)(?:published|selfsignupenabled)[""']?\s*(?!:-)[:=]"
        + @"|(?:withenvironment|setenvironmentvariable)\s*\(\s*[@$]{0,2}[""']merchantagreement(?::|__)(?:published|selfsignupenabled)[""']\s*,"
        + @"|\[\s*[@$]{0,2}[""']merchantagreement(?::|__)(?:published|selfsignupenabled)[""']\s*\]\s*=(?!=)"
        + @"|--merchantagreement(?::|__)(?:published|selfsignupenabled)\s+[""']?(?:true\b|false\b|\$)"
        + @"|\bname[""']?\s*[:=]\s*[""']?merchantagreement(?::|__)(?:published|selfsignupenabled)\b"
        + @"|merchantagreement[""']?\s*:\s*\{\s*[""']?(?:published|selfsignupenabled)[""']?\s*:"
        + @"|^\s*[""']selfsignupenabled[""']\s*:"
        + @"|^\s*selfsignupenabled\s*:[^,;)]*$"
        + @"|\{[^{}()]*?\bselfsignupenabled[""']?\s*:"
        + @"|keyvaluepair\s*<[^>]*>\s*\(\s*[@$]{0,2}[""']merchantagreement(?::|__)(?:published|selfsignupenabled)[""']\s*,"
        + @"|\{\s*[@$]{0,2}[""']merchantagreement(?::|__)(?:published|selfsignupenabled)[""']\s*,",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Lines of <paramref name="text"/> that set the gate. Whole-line <c>#</c> and <c>//</c> comments
    /// are skipped (like #1303's guard), so "never set the key" notes and STOP/echo messages
    /// that only name the key pass. A line that starts with <c>,</c> is first joined to a previous
    /// line ending in a quote, so <c>WithEnvironment("KEY"</c> / <c>, "true")</c> split over two
    /// lines is still caught (Security P3-A). A line after <c>(</c> is joined the same way, so
    /// <c>WithEnvironment(</c> / <c>"KEY", "true")</c> split over two lines is caught (Security P3-1).
    /// A <c>Published</c> key on its own line under a <c>MerchantAgreement</c> YAML/JSON block is
    /// also a setting (Reviewer L1); a <c>Published</c> key under any other section is not.
    /// </summary>
    internal static IReadOnlyList<string> GateSettingLines(string text)
    {
        var joined = LeadingContentAfterOpenParen.Replace(
            LeadingCommaAfterQuote.Replace(text, "$1,"),
            "$1");
        var hits = joined
            .Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l =>
            {
                var t = l.TrimStart();
                return !t.StartsWith('#') && !t.StartsWith("//", StringComparison.Ordinal);
            })
            .Where(l => GateKey.IsMatch(l))
            .ToList();

        foreach (var line in NestedPublishedInMerchantAgreement(joined))
        {
            if (!hits.Contains(line))
                hits.Add(line);
        }

        return hits;
    }

    private static readonly System.Text.RegularExpressions.Regex LeadingCommaAfterQuote = new(
        @"([""'])[ \t]*\r?\n\s*,",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex LeadingContentAfterOpenParen = new(
        @"(\()[ \t]*\r?\n\s*",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex MerchantAgreementSectionOpener = new(
        @"^[""']?merchantagreement[""']?\s*:\s*\{?\s*(?:#.*)?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex NestedPublishedKey = new(
        @"^[""']?published[""']?\s*:",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Reviewer L1: a <c>Published</c> key on its own line under a <c>MerchantAgreement</c>
    /// block (multi-line YAML indent or pretty-printed JSON braces).
    /// </summary>
    private static IEnumerable<string> NestedPublishedInMerchantAgreement(string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        var inSection = false;
        var braceDepth = 0;
        var yaml = false;
        var sectionIndent = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();
            var isComment = trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal);
            var isBlank = string.IsNullOrWhiteSpace(line);
            var indent = line.Length - trimmed.Length;

            if (!inSection)
            {
                if (isComment || isBlank)
                    continue;
                if (!MerchantAgreementSectionOpener.IsMatch(trimmed))
                    continue;

                inSection = true;
                sectionIndent = indent;
                braceDepth = CountChar(line, '{') - CountChar(line, '}');
                yaml = braceDepth <= 0;
                continue;
            }

            if (yaml)
            {
                if (isBlank || isComment)
                    continue;
                if (indent <= sectionIndent)
                {
                    inSection = false;
                    i--;
                    continue;
                }

                if (NestedPublishedKey.IsMatch(trimmed))
                    yield return line;
                continue;
            }

            if (!isComment && !isBlank && braceDepth > 0 && NestedPublishedKey.IsMatch(trimmed))
                yield return line;

            braceDepth += CountChar(line, '{') - CountChar(line, '}');
            if (braceDepth <= 0)
                inSection = false;
        }
    }

    private static int CountChar(string s, char c)
    {
        var n = 0;
        foreach (var ch in s)
        {
            if (ch == c)
                n++;
        }

        return n;
    }

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules", ".git", "backup",
    };

    private static IEnumerable<string> EnumerateFiles(string root)
    {
        if (!Directory.Exists(root))
            yield break;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            foreach (var f in Directory.EnumerateFiles(dir))
                yield return f;
            foreach (var d in Directory.EnumerateDirectories(dir))
            {
                if (!SkippedDirectories.Contains(Path.GetFileName(d)))
                    pending.Push(d);
            }
        }
    }

    /// <summary>
    /// Every deploy surface that could set the gate: IaC, the AppHost, deploy/CI scripts,
    /// GitHub workflows, every pipeline YAML (root <c>azure-pipelines.yml</c> and any other
    /// <c>*.yml</c>/<c>*.yaml</c> outside <c>backup/</c>), and every <c>launchSettings.json</c>.
    /// </summary>
    internal static IReadOnlyList<string> GuardedFiles()
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dir in new[] { "infra", "aspire", "scripts", ".github" })
            files.UnionWith(EnumerateFiles(Path.Combine(RepoRoot, dir)));
        foreach (var f in EnumerateFiles(RepoRoot))
        {
            var name = Path.GetFileName(f);
            if (name.Equals("launchSettings.json", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
                files.Add(f);
        }
        return files.ToList();
    }

    [Fact]
    public void GuardedFiles_IncludeEveryDeploySurface()
    {
        var relative = GuardedFiles()
            .Select(f => Path.GetRelativePath(RepoRoot, f).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();

        Assert.Contains("azure-pipelines.yml", relative);
        Assert.Contains("src/api/ArggonStores.Api/Properties/launchSettings.json", relative);
        Assert.Contains(relative, f => f.StartsWith("scripts/deploy/", StringComparison.Ordinal));
        Assert.Contains(relative, f => f.StartsWith(".github/", StringComparison.Ordinal));
        Assert.Contains(relative, f => f.StartsWith("infra/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("MerchantAgreement__Published=true")]
    [InlineData("merchantagreement__published=true")]
    [InlineData("\"MERCHANTAGREEMENT:PUBLISHED\": \"true\"")]
    [InlineData("name: 'MerchantAgreement__Published'")]
    [InlineData("--MerchantAgreement:published=True")]
    [InlineData("  --set-env-vars MerchantAgreement__Published=true \\")]
    [InlineData("      MERCHANTAGREEMENT__PUBLISHED: 'false'")]
    [InlineData("        - name: merchantagreement__published")]
    [InlineData("{ \"name\": \"MerchantAgreement__Published\", \"value\": \"true\" }")]
    [InlineData("api.WithEnvironment(\"MerchantAgreement__Published\", \"true\")")]
    [InlineData("context.EnvironmentVariables[\"MerchantAgreement__Published\"] = \"true\"")]
    [InlineData("builder.Configuration[\"MerchantAgreement:Published\"] = \"true\";")]
    [InlineData("[Environment]::SetEnvironmentVariable(\"MerchantAgreement__Published\", \"true\", \"Process\")")]
    [InlineData("dotnet run -- --MerchantAgreement:Published true")]
    [InlineData("{\"MerchantAgreement:Published\":true}")]
    [InlineData("{\"MerchantAgreement\":{\"Published\":true}}")]
    [InlineData("MerchantAgreement: { Published: true }")]
    // The legacy key (#1299) is not read any more, but setting it deploy-side is still flagged.
    [InlineData("MerchantAgreement__SelfSignupEnabled=true")]
    [InlineData("merchantagreement__selfsignupenabled=true")]
    [InlineData("\"MERCHANTAGREEMENT:SELFSIGNUPENABLED\": \"true\"")]
    [InlineData("name: 'MerchantAgreement__SelfSignupEnabled'")]
    [InlineData("--MerchantAgreement:selfSignupEnabled=True")]
    [InlineData("  --set-env-vars MerchantAgreement__SelfSignupEnabled=true \\")]
    [InlineData("export MERCHANTAGREEMENT__SELFSIGNUPENABLED = false")]
    [InlineData("      MerchantAgreement__SelfSignupEnabled: 'false'")]
    [InlineData("        - name: merchantagreement__selfsignupenabled")]
    [InlineData("{ \"name\": \"MerchantAgreement__SelfSignupEnabled\", \"value\": \"true\" }")]
    [InlineData("$env:MerchantAgreement__SelfSignupEnabled = 'true'")]
    [InlineData("    \"SelfSignupEnabled\": true")]
    [InlineData("  selfSignupEnabled: true")]
    // Reviewer M-B: Aspire AppHost and C# indexer forms.
    [InlineData("    .WithEnvironment(\"MerchantAgreement__SelfSignupEnabled\", \"true\")")]
    [InlineData("    .WithEnvironment(\"merchantagreement__selfsignupenabled\", selfSignupParam)")]
    [InlineData("builder.Configuration[\"MerchantAgreement:SelfSignupEnabled\"] = \"true\";")]
    [InlineData("config['MERCHANTAGREEMENT__SELFSIGNUPENABLED'] = 'true'")]
    // Security P2 (issuecomment-6782581697): the two planted AppHost forms, exactly.
    [InlineData("api.WithEnvironment(\"MerchantAgreement__SelfSignupEnabled\", \"true\")")]
    [InlineData("context.EnvironmentVariables[\"MerchantAgreement__SelfSignupEnabled\"] = \"true\"")]
    // Security P3: compact single-line nested JSON.
    [InlineData("{\"MerchantAgreement\":{\"SelfSignupEnabled\":true}}")]
    // Reviewer L1: space-separated CLI, one-line JSON/YAML, PowerShell.
    [InlineData("dotnet run -- --MerchantAgreement:SelfSignupEnabled true")]
    [InlineData("dotnet ArggonStores.Api.dll --merchantagreement__selfsignupenabled \"$OPEN\"")]
    [InlineData("{\"MerchantAgreement:SelfSignupEnabled\":true}")]
    [InlineData("{ \"MerchantAgreement\": { \"SelfSignupEnabled\": true } }")]
    [InlineData("MerchantAgreement: { SelfSignupEnabled: true }")]
    [InlineData("env: { MerchantAgreement__SelfSignupEnabled: 'true' }")]
    [InlineData("[Environment]::SetEnvironmentVariable(\"MerchantAgreement__SelfSignupEnabled\", \"true\", \"Process\")")]
    // Reviewer L1 (#1299 review 5851780055): pins for the nested alternatives (7, 8, 9).
    [InlineData("    \"SelfSignupEnabled\": true,")]
    [InlineData("MerchantAgreement: { TermsVersion: v1, SelfSignupEnabled: true }")]
    [InlineData("{ \"TermsVersion\": \"v1\", \"SelfSignupEnabled\": true }")]
    [InlineData("Environment.SetEnvironmentVariable(\"MerchantAgreement__Published\", \"true\");")]
    // Security P3-1 (#1305 comment 6786165089): setting forms the narrowed guard had missed.
    [InlineData("api.WithEnvironment(\n    \"MerchantAgreement__Published\", \"true\");")]
    [InlineData("api.WithEnvironment(@\"MerchantAgreement__Published\", \"true\");")]
    [InlineData("api.WithEnvironment($\"MerchantAgreement__Published\", \"true\");")]
    [InlineData("Environment.SetEnvironmentVariable(@\"MerchantAgreement__Published\", \"true\");")]
    [InlineData("new KeyValuePair<string, string?>(\"MerchantAgreement:Published\", \"true\")")]
    [InlineData("new Dictionary<string,string?> { { \"MerchantAgreement:Published\", \"true\" } };")]
    [InlineData(": \"${MerchantAgreement__Published:=true}\"")]
    [InlineData("api.WithEnvironment(\n    \"MerchantAgreement__SelfSignupEnabled\", \"true\");")]
    [InlineData("api.WithEnvironment(@\"MerchantAgreement__SelfSignupEnabled\", \"true\");")]
    [InlineData("api.WithEnvironment($\"MerchantAgreement__SelfSignupEnabled\", \"true\");")]
    [InlineData("Environment.SetEnvironmentVariable(@\"MerchantAgreement__SelfSignupEnabled\", \"true\");")]
    [InlineData("new KeyValuePair<string, string?>(\"MerchantAgreement:SelfSignupEnabled\", \"true\")")]
    [InlineData("new Dictionary<string,string?> { { \"MerchantAgreement:SelfSignupEnabled\", \"true\" } };")]
    [InlineData(": \"${MerchantAgreement__SelfSignupEnabled:=true}\"")]
    public void GateKeyMatcher_IsCaseInsensitive_InBothForms(string line)
    {
        Assert.Matches(GateKey, line);
        Assert.Single(GateSettingLines(line));
    }

    /// <summary>
    /// Mentions are not settings (Reviewer M-A / L1): comments, STOP/echo text, guard patterns,
    /// and the exact lines #1303 (6b3c09d0) adds under <c>scripts/</c> must not trip the guard.
    /// </summary>
    [Theory]
    // Comments (whole-line), even ones that show an assignment.
    [InlineData("# never set or toggle MerchantAgreement__SelfSignupEnabled")]
    [InlineData("  # MerchantAgreement__SelfSignupEnabled=true would open self-signup; don't.")]
    [InlineData("// MerchantAgreement:SelfSignupEnabled: true is forbidden in launchSettings")]
    // echo / STOP messages that only name the key.
    [InlineData("echo \"STOP: do not enable MerchantAgreement__SelfSignupEnabled before Legal publishes the texts\" >&2")]
    [InlineData("echo \"STOP: MerchantAgreement:SelfSignupEnabled must stay absent or false\"")]
    [InlineData("grep -qiE 'MerchantAgreement__SelfSignupEnabled' \"$f\" && echo found")]
    [InlineData("public bool SelfSignupEnabled { get; set; }")]
    // #1303 @ 6b3c09d0, scripts/deploy/deploy-prod.sh:524/:527/:546.
    [InlineData("# required), and #1299 closes the endpoint (MerchantAgreement.SelfSignupClosed).")]
    [InlineData("# rows) and never set or toggle MerchantAgreement__SelfSignupEnabled or")]
    [InlineData("  echo \"Admin login failed (HTTP $code). This deploy does not create the admin via public self-signup (POST /api/stores/register). If the account is missing, provision it through an approved ops path (not by enabling MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published), then re-run.\" >&2")]
    // #1303 @ 6b3c09d0, scripts/tests/deploy-gates-yaml.test.sh:170/:176/:179/:183.
    [InlineData("# MerchantAgreement__Published; the old SelfSignupEnabled key must not be set either.")]
    [InlineData("gate_pat='merchantagreement__(selfsignupenabled|published)[[:space:]]*=|merchantagreement:(selfsignupenabled|published)[[:space:]]*='")]
    [InlineData("    echo \"FAIL ${_f#\"$ROOT\"/} assigns MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published (any case)\"")]
    [InlineData("[ \"$gate_assign\" = 0 ] && ok \"no scripts/deploy/*.sh sets or toggles MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published (any letter case, Security #1299 P2-2 / #1305)\"   || ko \"deploy scripts must not set or toggle MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published in any letter case (Security #1299 P2-2 / #1305)\"")]
    // The same for MerchantAgreement:Published (#1305) and the plain word "published".
    [InlineData("# never set or toggle MerchantAgreement__Published")]
    [InlineData("echo \"STOP: MerchantAgreement:Published stays absent or false until Legal publishes the texts\" >&2")]
    [InlineData("public bool Published { get; set; }")]
    [InlineData("    types: [published]")]
    [InlineData("check \"off: SPA published as before, no rollout commands, no bake\" 0 \"$rc\"")]
    // Read-backs: a jq select on the env entry name, and a getenv call.
    [InlineData("az containerapp show -n api -g rg --query properties.template.containers[0].env | jq -r '.[] | select(.name==\"MerchantAgreement__SelfSignupEnabled\") | .value'")]
    [InlineData("val=$(printenv \"MerchantAgreement__SelfSignupEnabled\")")]
    [InlineData("jq -r '.[] | select(.name==\"MerchantAgreement__Published\") | .value'")]
    [InlineData("echo \"STOP: --MerchantAgreement:SelfSignupEnabled must never be passed\"")]
    // Reviewer L2: comma-separated key lists, indexer reads/comparisons, C# named arguments.
    [InlineData("az containerapp show -n api -g rg --query properties.template.containers[0].env -o json | jq -r '.[] | select(.name | IN(\"MerchantAgreement__SelfSignupEnabled\",\"MerchantAgreement__Published\")) | \"\\(.name)=\\(.value)\"'")]
    [InlineData("jq -r '.[] | select(.name | IN(\"MerchantAgreement__Published\", \"MerchantAgreement__SelfSignupEnabled\")) | .value'")]
    [InlineData("keys=(\"MerchantAgreement__Published\", \"MerchantAgreement__SelfSignupEnabled\")")]
    [InlineData("if (cfg[\"MerchantAgreement:Published\"] == \"true\") throw new InvalidOperationException();")]
    [InlineData("var raw = configuration[\"MerchantAgreement:SelfSignupEnabled\"];")]
    [InlineData("var opts = new GateOptions(selfSignupEnabled: true);")]
    [InlineData("    Run(store, selfSignupEnabled: false)")]
    [InlineData("        selfSignupEnabled: false,")]
    [InlineData("        selfSignupEnabled: config.Open);")]
    [InlineData("var opts = new GateOptions(published: true);")]
    // Security P3-B (#1299 comment 6783539196): JMESPath and shell read-backs.
    [InlineData("az containerapp show -n api -g rg --query \"properties.template.containers[0].env[?name=='MerchantAgreement__SelfSignupEnabled'].value\" -o tsv")]
    [InlineData("az containerapp show -n api -g rg --query \"properties.template.containers[0].env[?name=='MerchantAgreement__Published'].value\" -o tsv")]
    [InlineData("open=\"${MerchantAgreement__SelfSignupEnabled:-false}\"")]
    [InlineData("[ \"${MerchantAgreement__Published:-false}\" = false ] || { echo STOP; exit 1; }")]
    // Reviewer L1: a Published key under any other section is not a gate setting.
    [InlineData("SomeOtherSection:\n  Published: true")]
    [InlineData("SubscriptionPlan:\n  Published: true")]
    [InlineData("\"SubscriptionPlan\": {\n  \"Published\": true\n}")]
    [InlineData("MerchantAgreement:\n  # Published: true\n  TermsVersion: v1")]
    public void GateKeyMatcher_IgnoresMentions(string line)
    {
        Assert.Empty(GateSettingLines(line));
    }

    /// <summary>
    /// Security P2: plant each AppHost form in a temp copy of a real <c>aspire/ArggonStores.AppHost/</c>
    /// file and check the same per-file scan <see cref="DeploySurfaces_DoNotSetSelfSignupGate"/> uses flags it,
    /// while the unmodified copy passes. The AppHost file must also be one of the guarded files.
    /// </summary>
    [Theory]
    [InlineData("api.WithEnvironment(\"MerchantAgreement__SelfSignupEnabled\", \"true\");")]
    [InlineData("context.EnvironmentVariables[\"MerchantAgreement__SelfSignupEnabled\"] = \"true\";")]
    [InlineData("api.WithEnvironment(\"MerchantAgreement__Published\", \"true\");")]
    [InlineData("context.EnvironmentVariables[\"MerchantAgreement__Published\"] = \"true\";")]
    public void DeploySurfaceScan_FlagsGatePlantedInAppHost(string planted)
    {
        var appHost = Path.Combine(RepoRoot, "aspire", "ArggonStores.AppHost", "Program.cs");
        Assert.Contains(appHost, GuardedFiles());

        var original = File.ReadAllText(appHost);
        var temp = Path.Combine(Path.GetTempPath(), $"apphost-{Guid.NewGuid():N}.cs");
        try
        {
            File.WriteAllText(temp, original);
            Assert.False(SetsGate(temp), "The unmodified AppHost copy must pass the scan.");

            File.WriteAllText(temp, original + Environment.NewLine + "    " + planted + Environment.NewLine);
            Assert.True(SetsGate(temp), $"The scan must flag a planted '{planted}'.");
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>The per-file check <see cref="DeploySurfaces_DoNotSetSelfSignupGate"/> applies.</summary>
    private static bool SetsGate(string path) => GateSettingLines(File.ReadAllText(path)).Count > 0;

    /// <summary>Security P3-A: a line break before the comma still counts as a setting.</summary>
    [Theory]
    [InlineData("api.WithEnvironment(\"MerchantAgreement__SelfSignupEnabled\"\n    , \"true\");")]
    [InlineData("api.WithEnvironment(\"MerchantAgreement__Published\"\r\n    , \"true\");")]
    [InlineData("[Environment]::SetEnvironmentVariable('MerchantAgreement__Published'  \n,'true')")]
    public void GateSettingLines_CatchesLineBreakBeforeComma(string text)
    {
        Assert.Single(GateSettingLines(text));
    }

    /// <summary>
    /// Reviewer L1 (#1305): a <c>Published</c> key on its own line under a
    /// <c>MerchantAgreement</c> YAML or pretty-printed JSON block is a setting.
    /// </summary>
    [Theory]
    [InlineData("MerchantAgreement:\n  Published: true")]
    [InlineData("MerchantAgreement:\n  TermsVersion: v1\n  Published: true")]
    [InlineData("  MerchantAgreement:\n    Published: true")]
    [InlineData("\"MerchantAgreement\": {\n  \"Published\": true\n}")]
    [InlineData("{\n  \"MerchantAgreement\": {\n    \"TermsVersion\": \"v1\",\n    \"Published\": true\n  }\n}")]
    [InlineData("MerchantAgreement: {\n  Published: true\n}")]
    public void GateSettingLines_CatchesMultilineNestedPublished(string text)
    {
        Assert.Single(GateSettingLines(text));
    }

    [Fact]
    public void DeploySurfaces_DoNotSetSelfSignupGate()
    {
        var offenders = GuardedFiles()
            .Where(SetsGate)
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        Assert.Empty(offenders);
    }
}
