using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ArggonStores.Api.Maintenance;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace ArggonStores.Tests.Security;

[CollectionDefinition(nameof(DataProtectionKeyRotationCollection), DisableParallelization = true)]
public sealed class DataProtectionKeyRotationCollection;

[Collection(nameof(DataProtectionKeyRotationCollection))]
public class DataProtectionKeyRotationTests : IClassFixture<PostgreSqlDatabaseFixture<DataProtectionKeyRotationTests>>, IDisposable
{
    private const string AccessTokenColumn = "mercadoPagoAccessTokenEncrypted";
    private const string WebhookSecretColumn = "mercadoPagoWebhookSecretEncrypted";
    private const string RefreshTokenColumn = "mercadoPagoRefreshTokenEncrypted";
    private const string FederationApiKeyColumn = "federationApiKeyEncrypted";
    private const string Certificate = "certificate";
    private const string Clear = "clear";

    private readonly PostgreSqlDatabaseFixture<DataProtectionKeyRotationTests> _fixture;
    private readonly ITestOutputHelper _output;
    private readonly string _root;
    private readonly Lazy<(string Path, string Password)> _certificate;

    public DataProtectionKeyRotationTests(PostgreSqlDatabaseFixture<DataProtectionKeyRotationTests> fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
        _root = Path.Combine(Path.GetTempPath(), "arggonstores-key-rotation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _certificate = new Lazy<(string Path, string Password)>(
            () => DataProtectionCertificateTests.WritePkcs12(Path.Combine(_root, "certificates"), "certificate.pfx"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Keys => Path.Combine(_root, "keys");

    [Fact]
    public async Task Inspect_OnARingWithAClearKey_ReportsBothAndWritesNothing()
    {
        await using var legacy = await InstallLegacyRingAsync();
        await using var inspect = Start(_certificate.Value);
        var clearKeyId = KeyOf(await inspect.ProtectAsync("a-new-credential"));
        var keysBefore = KeyFiles();
        var rowsBefore = await RowsAsync();

        var run = await inspect.RunAsync("inspect");

        run.AssertOneReportOnStdout();
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("inspect", run.Text("phase"));
        Assert.Equal("inspected", run.Outcome);
        Assert.Equal(JsonValueKind.Null, run.Report.GetProperty("verified").ValueKind);
        Assert.True(run.Report.GetProperty("certificateConfigured").GetBoolean());
        var key = Assert.Single(run.Report.GetProperty("keys").EnumerateArray());
        Assert.Equal(clearKeyId.ToString("D"), key.GetProperty("id").GetString());
        Assert.Equal($"key-{clearKeyId:D}.xml", key.GetProperty("file").GetString());
        Assert.Equal(Clear, key.GetProperty("atRest").GetString());
        Assert.False(key.GetProperty("revoked").GetBoolean());
        var created = DateTimeOffset.Parse(key.GetProperty("createdAtUtc").GetString()!);
        Assert.Equal(created, DateTimeOffset.Parse(key.GetProperty("activatedAtUtc").GetString()!));
        Assert.InRange(
            DateTimeOffset.Parse(key.GetProperty("expiresAtUtc").GetString()!) - created,
            TimeSpan.FromDays(90) - TimeSpan.FromMinutes(1),
            TimeSpan.FromDays(90) + TimeSpan.FromMinutes(1));
        Assert.Equal(clearKeyId.ToString("D"), run.Text("protectingKeyId"));
        Assert.Equal(Clear, run.Text("protectingKeyAtRest"));
        Assert.Equal(clearKeyId.ToString("D"), Assert.Single(run.Report.GetProperty("clearKeyIds").EnumerateArray()).GetString());

        var values = run.Report.GetProperty("values");
        Assert.Equal(
            new[] { FederationApiKeyColumn, AccessTokenColumn, RefreshTokenColumn, WebhookSecretColumn, "total" },
            values.EnumerateObject().Select(p => p.Name).Order());
        foreach (var column in values.EnumerateObject())
        {
            var expected = column.Name == "total" ? legacy.Rows.Count * 4 : legacy.Rows.Count;
            Assert.Equal(expected, column.Value.GetProperty("nonEmpty").GetInt32());
            Assert.Equal(expected, column.Value.GetProperty("decrypt").GetInt32());
            Assert.Equal(0, column.Value.GetProperty("notDecrypting").GetInt32());
            Assert.Equal(expected, column.Value.GetProperty("onProtectingKey").GetInt32());
            Assert.Equal(0, column.Value.GetProperty("onCertificateKeys").GetInt32());
            Assert.Equal(clearKeyId.ToString("D"), Assert.Single(column.Value.GetProperty("keyIds").EnumerateObject()).Name);
            Assert.Equal(expected, column.Value.GetProperty("keyIds").GetProperty(clearKeyId.ToString("D")).GetInt32());
        }

        var failures = run.Report.GetProperty("failures");
        Assert.Equal(legacy.Rows.Count * 4, failures.GetProperty("count").GetInt32());
        Assert.Equal(legacy.Rows.Select(r => r.StoreId.ToString("D")).Order(), failures.GetProperty("storeIds").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(
            new[] { "namesClearKey" },
            failures.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("reason").GetString()).Distinct());
        Assert.False(run.Report.GetProperty("mercadoPago").GetProperty("checked").GetBoolean());
        Assert.False(run.Report.GetProperty("antiforgery").GetProperty("checked").GetBoolean());
        AssertNoSecret(run, legacy.Rows);
        Assert.Equal(keysBefore, KeyFiles());
        Assert.Equal(rowsBefore, await RowsAsync());
        inspect.AssertHostNeverStarted();
    }

    [Fact]
    public async Task Create_WritesACertificateKey_AndNoRunningProcessMovesToIt()
    {
        await using var legacy = await InstallLegacyRingAsync();
        var clearKeyId = KeyOf((await ColumnsAsync(legacy.Rows[0].SettingsId))[0]!);
        var rowsBefore = await RowsAsync();
        await using var stale = Start(_certificate.Value);
        await using var creator = Start(_certificate.Value);
        Assert.Equal(clearKeyId, KeyOf(await stale.ProtectAsync("first")));
        Assert.Equal(clearKeyId, KeyOf(await creator.ProtectAsync("second")));

        var run = await creator.RunAsync("create");

        run.AssertOneReportOnStdout();
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("create", run.Text("phase"));
        Assert.Equal("created", run.Outcome);
        Assert.Equal(90, run.Report.GetProperty("newKeyLifetimeDays").GetInt32());
        var createdKeyId = Guid.Parse(run.Text("createdKeyId")!);
        Assert.NotEqual(clearKeyId, createdKeyId);
        Assert.Equal(JsonValueKind.Null, run.Report.GetProperty("reusedKeyId").ValueKind);
        var keys = run.Report.GetProperty("keys").EnumerateArray().ToList();
        Assert.Equal(2, keys.Count);
        Assert.Equal(clearKeyId.ToString("D"), keys[0].GetProperty("id").GetString());
        Assert.Equal(Clear, keys[0].GetProperty("atRest").GetString());
        Assert.Equal(createdKeyId.ToString("D"), keys[1].GetProperty("id").GetString());
        Assert.Equal(Certificate, keys[1].GetProperty("atRest").GetString());
        var created = DateTimeOffset.Parse(keys[1].GetProperty("createdAtUtc").GetString()!);
        Assert.Equal(created, DateTimeOffset.Parse(keys[1].GetProperty("activatedAtUtc").GetString()!));
        Assert.InRange(
            DateTimeOffset.Parse(keys[1].GetProperty("expiresAtUtc").GetString()!) - created,
            TimeSpan.FromDays(90) - TimeSpan.FromMinutes(1),
            TimeSpan.FromDays(90) + TimeSpan.FromMinutes(1));
        var createdXml = await File.ReadAllTextAsync(Path.Combine(Keys, $"key-{createdKeyId:D}.xml"));
        Assert.Contains("<encryptedSecret", createdXml);
        Assert.DoesNotContain("<masterKey", createdXml);
        Assert.True(File.Exists(Path.Combine(Keys, $"key-{clearKeyId:D}.xml")));

        Assert.Equal(clearKeyId, KeyOf(await creator.ProtectAsync("third")));
        Assert.Equal(clearKeyId, KeyOf(await stale.ProtectAsync("third")));
        await using var fresh = Start(_certificate.Value);
        Assert.Equal(createdKeyId, KeyOf(await fresh.ProtectAsync("fourth")));
        Assert.Equal(rowsBefore, await RowsAsync());
        AssertNoSecret(run, legacy.Rows);
        creator.AssertHostNeverStarted();
    }

    [Fact]
    public async Task Create_AfterAnInterruptedRun_ReusesTheKeyOfThatRun()
    {
        await using var legacy = await InstallLegacyRingAsync();
        await using var first = Start(_certificate.Value);
        var createdKeyId = Guid.Parse((await first.RunAsync("create")).Text("createdKeyId")!);

        await using var second = Start(_certificate.Value);
        var run = await second.RunAsync("create");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("reused", run.Outcome);
        Assert.Equal(createdKeyId.ToString("D"), run.Text("reusedKeyId"));
        Assert.Equal(JsonValueKind.Null, run.Report.GetProperty("createdKeyId").ValueKind);
        Assert.Equal(createdKeyId.ToString("D"), run.Text("protectingKeyId"));
        Assert.Equal(2, KeyFiles().Count);
    }

    [Fact]
    public async Task Reprotect_MovesEveryValueOntoTheNewKey_AndDeletesTheClearKey()
    {
        await using var legacy = await InstallLegacyRingAsync();
        var oldColumns = await ColumnsAsync(legacy.Rows[0].SettingsId);
        var clearKeyId = KeyOf(oldColumns[0]!);
        await using var creator = Start(_certificate.Value);
        var newKeyId = Guid.Parse((await creator.RunAsync("create")).Text("createdKeyId")!);
        await using var reprotector = Start(_certificate.Value);

        var run = await reprotector.RunAsync("reprotect");

        run.AssertOneReportOnStdout();
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("reprotect", run.Text("phase"));
        Assert.Equal("reprotected", run.Outcome);
        Assert.True(run.Report.GetProperty("verified").GetBoolean());
        Assert.Equal(legacy.Rows.Count * 4, run.Report.GetProperty("reprotected").GetInt32());
        Assert.Equal(0, run.Report.GetProperty("compareAndSwapRetries").GetInt32());
        Assert.True(run.Report.GetProperty("retire").GetBoolean());
        Assert.Equal($"key-{clearKeyId:D}.xml", Assert.Single(run.Report.GetProperty("removedFiles").EnumerateArray()).GetString());
        Assert.Empty(run.Report.GetProperty("clearKeysLeft").EnumerateArray());
        Assert.Empty(run.Report.GetProperty("clearKeyIds").EnumerateArray());
        Assert.Empty(run.Report.GetProperty("clearKeysStillNamed").EnumerateArray());
        Assert.Equal(0, run.Report.GetProperty("failures").GetProperty("count").GetInt32());
        Assert.Equal(newKeyId.ToString("D"), run.Text("protectingKeyId"));
        Assert.Equal(Certificate, run.Text("protectingKeyAtRest"));
        var key = Assert.Single(run.Report.GetProperty("keys").EnumerateArray());
        Assert.Equal(newKeyId.ToString("D"), key.GetProperty("id").GetString());
        Assert.Equal(Certificate, key.GetProperty("atRest").GetString());
        var total = run.Report.GetProperty("values").GetProperty("total");
        Assert.Equal(legacy.Rows.Count * 4, total.GetProperty("onCertificateKeys").GetInt32());
        Assert.Equal(legacy.Rows.Count * 4, total.GetProperty("onProtectingKey").GetInt32());
        Assert.Equal(newKeyId.ToString("D"), Assert.Single(total.GetProperty("keyIds").EnumerateObject()).Name);
        Assert.False(File.Exists(Path.Combine(Keys, $"key-{clearKeyId:D}.xml")));
        Assert.Equal($"key-{newKeyId:D}.xml", Assert.Single(KeyFiles().Keys));

        await using var later = Start(_certificate.Value);
        foreach (var row in legacy.Rows)
        {
            var columns = await ColumnsAsync(row.SettingsId);
            Assert.All(columns, column => Assert.Equal(newKeyId, KeyOf(column!)));
            Assert.Equal(row.AccessToken, await later.UnprotectAsync(columns[0]!));
            Assert.Equal(row.WebhookSecret, await later.UnprotectAsync(columns[1]!));
            Assert.Equal(row.RefreshToken, await later.UnprotectAsync(columns[2]!));
            Assert.Equal(row.FederationApiKey, await later.UnprotectAsync(columns[3]!));
        }

        await Assert.ThrowsAsync<CryptographicException>(() => later.UnprotectAsync(oldColumns[0]!));
        Assert.Equal("nothingToDo", (await later.RunAsync("create")).Outcome);
        AssertNoSecret(run, legacy.Rows);
        reprotector.AssertHostNeverStarted();
    }

    [Fact]
    public async Task Reprotect_WithNoRetire_KeepsTheClearKeyUntilALaterRunRetiresIt()
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        var clearKeyId = KeyOf((await ColumnsAsync(legacy.Rows[0].SettingsId))[0]!);
        await using var creator = Start(_certificate.Value);
        var newKeyId = Guid.Parse((await creator.RunAsync("create")).Text("createdKeyId")!);
        await using var keeper = Start(_certificate.Value);

        var kept = await keeper.RunAsync("reprotect", "--no-retire");

        Assert.Equal(0, kept.ExitCode);
        Assert.Equal("reprotected", kept.Outcome);
        Assert.False(kept.Report.GetProperty("retire").GetBoolean());
        Assert.Empty(kept.Report.GetProperty("removedFiles").EnumerateArray());
        Assert.Equal(clearKeyId.ToString("D"), Assert.Single(kept.Report.GetProperty("clearKeysLeft").EnumerateArray()).GetString());
        Assert.True(File.Exists(Path.Combine(Keys, $"key-{clearKeyId:D}.xml")));
        Assert.Equal(newKeyId, KeyOf((await ColumnsAsync(legacy.Rows[0].SettingsId))[0]!));

        await using var next = Start(_certificate.Value);
        var created = await next.RunAsync("create");
        Assert.Equal("reused", created.Outcome);
        Assert.Equal(newKeyId.ToString("D"), created.Text("reusedKeyId"));
        var retired = await next.RunAsync("reprotect");
        Assert.Equal(0, retired.ExitCode);
        Assert.Equal("alreadyOnProtectingKey", retired.Outcome);
        Assert.Equal(0, retired.Report.GetProperty("reprotected").GetInt32());
        Assert.Equal($"key-{clearKeyId:D}.xml", Assert.Single(retired.Report.GetProperty("removedFiles").EnumerateArray()).GetString());
        Assert.Empty(retired.Report.GetProperty("clearKeysLeft").EnumerateArray());
        Assert.False(File.Exists(Path.Combine(Keys, $"key-{clearKeyId:D}.xml")));
        Assert.Single(KeyFiles());
        var done = await next.RunAsync("create");
        Assert.Equal(0, done.ExitCode);
        Assert.Equal("nothingToDo", done.Outcome);
        Assert.Single(KeyFiles());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reprotect_NeverOverwritesWhatAnotherWriterStoredMeanwhile(bool writtenWithTheNewKey)
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        await using var creator = Start(_certificate.Value);
        await creator.RunAsync("create");
        await using var live = Start(_certificate.Value);
        await using var reprotector = Start(_certificate.Value);
        var writer = writtenWithTheNewKey ? live : legacy.Process;
        var plaintext = "written-meanwhile-" + Guid.NewGuid().ToString("N");
        var interferences = 0;
        reprotector.Seams = new DataProtectionKeyRotationSeams
        {
            BeforeCompareAndSwap = async (settingsId, column) =>
            {
                if (column != nameof(StoreSettings.MercadoPagoAccessTokenEncrypted) || interferences != 0)
                {
                    return;
                }

                interferences++;
                await SetAccessTokenAsync(settingsId, await writer.ProtectAsync(plaintext));
            },
        };

        var run = await reprotector.RunAsync("reprotect");

        Assert.Equal(1, interferences);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(0, run.Report.GetProperty("failures").GetProperty("count").GetInt32());
        Assert.Equal(writtenWithTheNewKey ? 3 : 4, run.Report.GetProperty("reprotected").GetInt32());
        Assert.Equal(writtenWithTheNewKey ? 0 : 1, run.Report.GetProperty("compareAndSwapRetries").GetInt32());
        var stored = (await ColumnsAsync(legacy.Rows[0].SettingsId))[0];
        Assert.NotEqual(legacy.Rows[0].AccessToken, await live.UnprotectAsync(stored!));
        Assert.Equal(plaintext, await live.UnprotectAsync(stored!));
        Assert.Equal(KeyOf(await live.ProtectAsync("any")), KeyOf(stored!));
    }

    [Fact]
    public async Task Reprotect_WithAValueThatDoesNotDecrypt_ReprotectsTheRestAndDeletesNothing()
    {
        await using var legacy = await InstallLegacyRingAsync();
        var tampered = ((await ColumnsAsync(legacy.Rows[0].SettingsId))[1]!).ToCharArray();
        tampered[tampered.Length / 2] = tampered[tampered.Length / 2] == 'A' ? 'B' : 'A';
        var corrupt = new string(tampered);
        await SetWebhookSecretAsync(legacy.Rows[0].SettingsId, corrupt);
        var garbage = "not-a-protected-value";
        await SetRefreshTokenAsync(legacy.Rows[1].SettingsId, garbage);
        var clearKeyId = KeyOf((await ColumnsAsync(legacy.Rows[0].SettingsId))[0]!);
        await using var creator = Start(_certificate.Value);
        await creator.RunAsync("create");
        await using var reprotector = Start(_certificate.Value);

        var run = await reprotector.RunAsync("reprotect");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("notVerified", run.Outcome);
        Assert.False(run.Report.GetProperty("verified").GetBoolean());
        Assert.Equal(6, run.Report.GetProperty("reprotected").GetInt32());
        var failures = run.Report.GetProperty("failures");
        Assert.Equal(2, failures.GetProperty("count").GetInt32());
        Assert.Equal(legacy.Rows.Select(r => r.StoreId.ToString("D")).Order(), failures.GetProperty("storeIds").EnumerateArray().Select(s => s.GetString()));
        var tamperedFailure = Assert.Single(failures.GetProperty("items").EnumerateArray(), i => i.GetProperty("storeId").GetString() == legacy.Rows[0].StoreId.ToString("D"));
        Assert.Equal(WebhookSecretColumn, tamperedFailure.GetProperty("column").GetString());
        Assert.Equal("doesNotDecrypt", tamperedFailure.GetProperty("reason").GetString());
        var garbageFailure = Assert.Single(failures.GetProperty("items").EnumerateArray(), i => i.GetProperty("storeId").GetString() == legacy.Rows[1].StoreId.ToString("D"));
        Assert.Equal(RefreshTokenColumn, garbageFailure.GetProperty("column").GetString());
        Assert.Equal("unparseable", garbageFailure.GetProperty("reason").GetString());
        Assert.Equal(clearKeyId.ToString("D"), Assert.Single(run.Report.GetProperty("clearKeysStillNamed").EnumerateArray()).GetString());
        Assert.Empty(run.Report.GetProperty("removedFiles").EnumerateArray());
        Assert.True(File.Exists(Path.Combine(Keys, $"key-{clearKeyId:D}.xml")));
        Assert.Equal(corrupt, (await ColumnsAsync(legacy.Rows[0].SettingsId))[1]);
        Assert.Equal(garbage, (await ColumnsAsync(legacy.Rows[1].SettingsId))[2]);
        Assert.Equal(legacy.Rows[0].AccessToken, await reprotector.UnprotectAsync((await ColumnsAsync(legacy.Rows[0].SettingsId))[0]!));
    }

    [Fact]
    public async Task Reprotect_OnAProcessThatStillProtectsWithTheClearKey_ChangesNothing()
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        var rowsBefore = await RowsAsync();
        await using var early = Start(_certificate.Value);

        var run = await early.RunAsync("reprotect");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("protectingKeyNotProtectedAtRest", run.Outcome);
        Assert.Equal(JsonValueKind.Null, run.Report.GetProperty("reprotected").ValueKind);
        Assert.Equal(rowsBefore, await RowsAsync());
        Assert.Single(KeyFiles());
    }

    [Theory]
    [InlineData("create")]
    [InlineData("reprotect")]
    public async Task CreateAndReprotect_WithoutACertificate_WriteNothing(string phase)
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        var rowsBefore = await RowsAsync();

        var run = await legacy.Process.RunAsync(phase);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("certificateMissing", run.Outcome);
        Assert.False(run.Report.GetProperty("certificateConfigured").GetBoolean());
        Assert.Equal(rowsBefore, await RowsAsync());
        Assert.Single(KeyFiles());
    }

    [Fact]
    public async Task Reprotect_OnAnEmptyRing_FindsNothingToProtectWith_AndWritesNoKey()
    {
        await _fixture.ResetDatabaseAsync();
        await using var empty = Start(_certificate.Value);

        var refused = await empty.RunAsync("reprotect");

        Assert.Equal(1, refused.ExitCode);
        Assert.Equal("noProtectingKey", refused.Outcome);
        Assert.Empty(RunKeys(refused));
        Assert.Empty(KeyFiles());

        var created = await empty.RunAsync("create");
        await using var fresh = Start(_certificate.Value);
        var stillEmpty = await fresh.RunAsync("reprotect");

        Assert.Equal(0, created.ExitCode);
        Assert.Equal("created", created.Outcome);
        Assert.Single(KeyFiles());
        Assert.Equal(0, stillEmpty.ExitCode);
        Assert.Equal("alreadyOnProtectingKey", stillEmpty.Outcome);
        Assert.Single(RunKeys(stillEmpty));
    }

    [Fact]
    public async Task Reprotect_OnARingWhoseOnlyKeyExpired_ChangesNothing_AndWritesNoKey()
    {
        await _fixture.ResetDatabaseAsync();
        await using var owner = Start(_certificate.Value);
        var expired = owner.CreateKey(TimeSpan.FromHours(-1));
        await using var reprotector = Start(_certificate.Value);

        var run = await reprotector.RunAsync("reprotect");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("protectingKeyNotActive", run.Outcome);
        Assert.Equal(expired.ToString("D"), run.Text("protectingKeyId"));
        Assert.Single(KeyFiles());
        Assert.Equal(JsonValueKind.Null, run.Report.GetProperty("reprotected").ValueKind);
    }

    [Fact]
    public async Task Verify_OnALegacyRing_IsNotVerified_AndWritesNothing()
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        await using var verify = Start(_certificate.Value);
        var keysBefore = KeyFiles();
        var rowsBefore = await RowsAsync();

        var run = await verify.RunAsync("verify");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("notVerified", run.Outcome);
        Assert.False(run.Report.GetProperty("verified").GetBoolean());
        Assert.Equal(legacy.Rows[0].StoreId.ToString("D"), Assert.Single(run.Report.GetProperty("failures").GetProperty("storeIds").EnumerateArray()).GetString());
        Assert.Equal(KeyOf((await ColumnsAsync(legacy.Rows[0].SettingsId))[0]!).ToString("D"), Assert.Single(run.Report.GetProperty("clearKeysStillNamed").EnumerateArray()).GetString());
        Assert.Equal(keysBefore, KeyFiles());
        Assert.Equal(rowsBefore, await RowsAsync());
        verify.AssertHostNeverStarted();
    }

    [Fact]
    public async Task Verify_AfterTheRotation_ReportsMercadoPagoAndTheAntiforgeryRoundTrip()
    {
        await using var legacy = await InstallLegacyRingAsync();
        var third = await SeedAsync(legacy.Process, enabled: true, userId: "9", federation: false);
        await using var creator = Start(_certificate.Value);
        var newKeyId = Guid.Parse((await creator.RunAsync("create")).Text("createdKeyId")!);
        await using var reprotector = Start(_certificate.Value);
        await reprotector.RunAsync("reprotect");
        await using var verify = Start(_certificate.Value);
        var tokens = new[] { legacy.Rows[0].AccessToken, third.AccessToken }.ToHashSet(StringComparer.Ordinal);
        var seen = new List<(Uri Uri, string? Authorization)>();
        verify.Seams = new DataProtectionKeyRotationSeams
        {
            MercadoPagoHandler = new Handler(request =>
            {
                seen.Add((request.RequestUri!, request.Headers.Authorization?.ToString()));
                return tokens.Contains(request.Headers.Authorization?.Parameter ?? "")
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":424242,\"nickname\":\"a-seller\"}") }
                    : new HttpResponseMessage(HttpStatusCode.Forbidden);
            }),
        };

        var run = await verify.RunAsync("verify");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("verified", run.Outcome);
        var mercadoPago = run.Report.GetProperty("mercadoPago");
        Assert.True(mercadoPago.GetProperty("checked").GetBoolean());
        Assert.False(mercadoPago.GetProperty("skipped").GetBoolean());
        var checks = mercadoPago.GetProperty("stores").EnumerateArray().ToList();
        Assert.Equal(2, checks.Count);
        Assert.All(checks, check => Assert.Equal(200, check.GetProperty("httpStatus").GetInt32()));
        var matching = Assert.Single(checks, check => check.GetProperty("storeId").GetString() == legacy.Rows[0].StoreId.ToString("D"));
        Assert.True(matching.GetProperty("idMatches").GetBoolean());
        var other = Assert.Single(checks, check => check.GetProperty("storeId").GetString() == third.StoreId.ToString("D"));
        Assert.False(other.GetProperty("idMatches").GetBoolean());
        Assert.Equal(JsonValueKind.Null, matching.GetProperty("error").ValueKind);
        Assert.Equal(2, seen.Count);
        Assert.Equal(new Uri("https://api.mercadopago.com/users/me"), seen[0].Uri);
        Assert.Equal(new Uri("https://api.mercadopago.com/users/me"), seen[1].Uri);
        Assert.Contains(seen, call => call.Authorization == "Bearer " + legacy.Rows[0].AccessToken);
        Assert.Contains(seen, call => call.Authorization == "Bearer " + third.AccessToken);
        var antiforgery = run.Report.GetProperty("antiforgery");
        Assert.True(antiforgery.GetProperty("checked").GetBoolean());
        Assert.True(antiforgery.GetProperty("roundTrip").GetBoolean());
        Assert.Equal(newKeyId.ToString("D"), antiforgery.GetProperty("keyId").GetString());
        AssertNoSecret(run, legacy.Rows.Append(third));
        verify.AssertHostNeverStarted();
    }

    [Fact]
    public async Task Verify_ReportsMercadoPagoAnswers_WithoutFailingTheRotation()
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        var second = await SeedAsync(legacy.Process, enabled: true, userId: "7");
        await using var creator = Start(_certificate.Value);
        await creator.RunAsync("create");
        await using var reprotector = Start(_certificate.Value);
        await reprotector.RunAsync("reprotect");
        await using var verify = Start(_certificate.Value);
        verify.Seams = new DataProtectionKeyRotationSeams
        {
            MercadoPagoHandler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("{\"message\":\"invalid_access_token\"}"),
            }),
        };
        var failed = 0;

        var run = await verify.RunAsync("verify");
        verify.Seams = new DataProtectionKeyRotationSeams
        {
            MercadoPagoHandler = new Handler(_ =>
            {
                failed++;
                throw new HttpRequestException("no route to Mercado Pago");
            }),
        };
        var unreachable = await verify.RunAsync("verify");
        var skipped = await verify.RunAsync("verify", "--skip-mercado-pago");

        Assert.Equal(0, run.ExitCode);
        Assert.All(
            run.Report.GetProperty("mercadoPago").GetProperty("stores").EnumerateArray(),
            check =>
            {
                Assert.Equal(401, check.GetProperty("httpStatus").GetInt32());
                Assert.Equal(JsonValueKind.Null, check.GetProperty("idMatches").ValueKind);
                Assert.Equal(JsonValueKind.Null, check.GetProperty("error").ValueKind);
            });
        Assert.Equal(0, unreachable.ExitCode);
        Assert.Equal(2, failed);
        Assert.All(
            unreachable.Report.GetProperty("mercadoPago").GetProperty("stores").EnumerateArray(),
            check =>
            {
                Assert.Equal(JsonValueKind.Null, check.GetProperty("httpStatus").ValueKind);
                Assert.Equal("requestFailed", check.GetProperty("error").GetString());
            });
        Assert.Equal(0, skipped.ExitCode);
        Assert.True(skipped.Report.GetProperty("mercadoPago").GetProperty("skipped").GetBoolean());
        Assert.False(skipped.Report.GetProperty("mercadoPago").GetProperty("checked").GetBoolean());
        Assert.Empty(skipped.Report.GetProperty("mercadoPago").GetProperty("stores").EnumerateArray());
        Assert.Equal(2, failed);
        Assert.Equal(3, verify.Runs);
        AssertNoSecret(skipped, legacy.Rows.Append(second));
    }

    [Fact]
    public async Task InspectAndVerify_OnARingWithinThreeDaysOfItsExpiry_LetTheFrameworkWriteNoKey()
    {
        await using var legacy = await InstallLegacyRingAsync(rows: 1);
        await using var owner = Start(_certificate.Value);
        owner.CreateKey(TimeSpan.FromHours(1));
        var before = KeyFiles();
        await using var process = Start(_certificate.Value);

        var inspected = await process.RunAsync("inspect");
        var verified = await process.RunAsync("verify");

        Assert.Equal(0, inspected.ExitCode);
        Assert.Equal("notVerified", verified.Outcome);
        Assert.Equal(0, verified.Report.GetProperty("values").GetProperty("total").GetProperty("notDecrypting").GetInt32());
        Assert.True(verified.Report.GetProperty("antiforgery").GetProperty("roundTrip").GetBoolean());
        Assert.Equal(before, KeyFiles());
        Assert.Equal(before.Keys.Order(), RunKeys(inspected).Order());
    }

    private RotationHost Start((string Path, string Password)? certificate) =>
        RotationHost.Start(_fixture.ConnectionString, Keys, certificate, _output);

    private async Task<LegacyRing> InstallLegacyRingAsync(int rows = 2)
    {
        await _fixture.ResetDatabaseAsync();
        var legacy = new LegacyRing { Process = Start(null) };
        legacy.Process.CreateKey(TimeSpan.FromDays(90));
        for (var i = 0; i < rows; i++)
        {
            legacy.Rows.Add(await SeedAsync(legacy.Process, enabled: i == 0, userId: i == 0 ? "424242" : null));
        }

        var xml = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(Keys, "key-*.xml")));
        Assert.Contains("<masterKey", xml);
        Assert.DoesNotContain("<encryptedSecret", xml);
        return legacy;
    }

    private async Task<SeededRow> SeedAsync(RotationHost process, bool enabled, string? userId, bool federation = true)
    {
        var row = new SeededRow(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "APP_USR-access-" + Guid.NewGuid().ToString("N"),
            "webhook-" + Guid.NewGuid().ToString("N"),
            "TG-" + Guid.NewGuid().ToString("N"),
            federation ? "federation-" + Guid.NewGuid().ToString("N") : null);
        await using var context = _fixture.CreateContext();
        context.Stores.Add(new Store(row.StoreId, "Key Rotation Store", "1 Key St", null, null, null, null, null, null, $"rotation-{row.StoreId:N}", DateTime.UtcNow));
        var settings = new StoreSettings(row.SettingsId, row.StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled,
            await process.ProtectAsync(row.AccessToken),
            "APP_USR-public-key",
            await process.ProtectAsync(row.WebhookSecret),
            "prod",
            userId,
            userId,
            await process.ProtectAsync(row.RefreshToken));
        if (row.FederationApiKey is not null)
        {
            settings.UpdateFederationCredentials(Guid.NewGuid(), await process.ProtectAsync(row.FederationApiKey), "https://store.example");
        }

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
        return row;
    }

    private Dictionary<string, string> KeyFiles() =>
        Directory.Exists(Keys)
            ? Directory.GetFiles(Keys).Order(StringComparer.Ordinal).ToDictionary(f => Path.GetFileName(f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))), StringComparer.Ordinal)
            : [];

    private async Task<Dictionary<Guid, string?[]>> RowsAsync()
    {
        await using var context = _fixture.CreateContext();
        var rows = await context.StoreSettings.AsNoTracking()
            .Select(s => new
            {
                s.Id,
                s.MercadoPagoUserId,
                s.MercadoPagoAccessTokenEncrypted,
                s.MercadoPagoWebhookSecretEncrypted,
                s.MercadoPagoRefreshTokenEncrypted,
                s.FederationApiKeyEncrypted,
            })
            .ToListAsync();
        return rows.ToDictionary(
            r => r.Id,
            r => new[] { r.MercadoPagoUserId, r.MercadoPagoAccessTokenEncrypted, r.MercadoPagoWebhookSecretEncrypted, r.MercadoPagoRefreshTokenEncrypted, r.FederationApiKeyEncrypted });
    }

    private async Task<string?[]> ColumnsAsync(Guid settingsId)
    {
        await using var context = _fixture.CreateContext();
        var row = await context.StoreSettings.AsNoTracking().SingleAsync(s => s.Id == settingsId);
        return [row.MercadoPagoAccessTokenEncrypted, row.MercadoPagoWebhookSecretEncrypted, row.MercadoPagoRefreshTokenEncrypted, row.FederationApiKeyEncrypted];
    }

    private async Task SetAccessTokenAsync(Guid settingsId, string value)
    {
        await using var context = _fixture.CreateContext();
        await context.StoreSettings.Where(s => s.Id == settingsId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MercadoPagoAccessTokenEncrypted, value));
    }

    private async Task SetRefreshTokenAsync(Guid settingsId, string value)
    {
        await using var context = _fixture.CreateContext();
        await context.StoreSettings.Where(s => s.Id == settingsId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MercadoPagoRefreshTokenEncrypted, value));
    }

    private async Task SetWebhookSecretAsync(Guid settingsId, string value)
    {
        await using var context = _fixture.CreateContext();
        await context.StoreSettings.Where(s => s.Id == settingsId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MercadoPagoWebhookSecretEncrypted, value));
    }

    private static List<string> RunKeys(RunResult run) =>
        run.Report.GetProperty("keys").EnumerateArray().Select(k => k.GetProperty("file").GetString()!).ToList();

    private static Guid KeyOf(string payload)
    {
        Assert.True(ProtectedPayloadHeader.TryReadKeyId(payload, out var keyId), "the value is not a protected payload");

        return keyId;
    }

    private static void AssertNoSecret(RunResult run, IEnumerable<SeededRow> rows)
    {
        var secrets = rows.SelectMany(row => new[] { row.AccessToken, row.WebhookSecret, row.RefreshToken, row.FederationApiKey })
            .OfType<string>()
            .ToList();
        Assert.NotEmpty(secrets);
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, run.Stdout, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, run.Stderr, StringComparison.Ordinal);
        }
    }

    private sealed record SeededRow(Guid SettingsId, Guid StoreId, string AccessToken, string WebhookSecret, string RefreshToken, string? FederationApiKey);

    private sealed class LegacyRing : IAsyncDisposable
    {
        internal required RotationHost Process { get; init; }

        internal List<SeededRow> Rows { get; } = [];

        public async ValueTask DisposeAsync() => await Process.DisposeAsync();
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }

    private sealed class RunResult(int exitCode, string stdout, string stderr)
    {
        internal int ExitCode { get; } = exitCode;

        internal string Stdout { get; } = stdout;

        internal string Stderr { get; } = stderr;

        internal JsonElement Report { get; } = JsonDocument.Parse(stdout[DataProtectionKeyRotation.ReportPrefix.Length..].TrimEnd()).RootElement.Clone();

        internal string? Outcome => Text("outcome");

        internal string? Text(string name) =>
            Report.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        internal void AssertOneReportOnStdout()
        {
            var line = Assert.Single(Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.StartsWith(DataProtectionKeyRotation.ReportPrefix, line);
            Assert.DoesNotContain(DataProtectionKeyRotation.ReportPrefix, Stderr, StringComparison.Ordinal);
        }
    }

    private sealed class RotationHost(WebApplication application, ITestOutputHelper output) : IAsyncDisposable
    {
        private readonly IStoreCredentialProtector _protector = application.Services.GetRequiredService<IStoreCredentialProtector>();

        internal DataProtectionKeyRotationSeams? Seams { get; set; }

        internal int Runs { get; private set; }

        internal static RotationHost Start(string connectionString, string keyDirectory, (string Path, string Password)? certificate, ITestOutputHelper output)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                ["DataProtection:FileSystemPath"] = keyDirectory,
                ["DataProtection:CertificatePath"] = certificate?.Path,
                ["DataProtection:CertificatePassword"] = certificate?.Password,
                ["Deployment:Mode"] = "SelfHosted",
            });
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Services.AddInfrastructure(builder.Configuration);
            builder.Services.Configure<KeyManagementOptions>(options => options.AutoGenerateKeys = false);
            builder.Services.AddAntiforgery(options =>
            {
                options.HeaderName = "X-CSRF-TOKEN";
                options.Cookie.Name = "arggonstores.antiforgery";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            });
            return new RotationHost(builder.Build(), output);
        }

        internal Task<string> ProtectAsync(string plaintext) => _protector.EncryptAsync(plaintext);

        internal Task<string> UnprotectAsync(string payload) => _protector.DecryptAsync(payload);

        internal Guid CreateKey(TimeSpan lifetime)
        {
            var now = DateTimeOffset.UtcNow;
            return application.Services.GetRequiredService<IKeyManager>().CreateNewKey(now, now + lifetime).KeyId;
        }

        internal async Task<RunResult> RunAsync(params string[] arguments)
        {
            var parsed = DataProtectionKeyRotationCommandLine.Parse([DataProtectionKeyRotationCommandLine.Flag, .. arguments]);
            Assert.Null(parsed.UsageError);
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            Runs++;

            var exitCode = await DataProtectionKeyRotation.RunAsync(application, parsed.Command!, stdout, stderr, Seams);
            output.WriteLine(stderr.ToString());
            output.WriteLine(stdout.ToString());

            return new RunResult(exitCode, stdout.ToString(), stderr.ToString());
        }

        internal void AssertHostNeverStarted()
        {
            Assert.False(application.Lifetime.ApplicationStarted.IsCancellationRequested);
            Assert.Empty(application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses ?? []);
        }

        public async ValueTask DisposeAsync() => await application.DisposeAsync();
    }
}
