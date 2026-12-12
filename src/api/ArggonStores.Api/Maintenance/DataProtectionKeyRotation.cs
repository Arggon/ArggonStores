using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArggonStores.Api.Maintenance;

internal sealed class DataProtectionKeyRotationSeams
{
    internal Func<Guid, string, Task>? BeforeCompareAndSwap { get; init; }

    internal HttpMessageHandler? MercadoPagoHandler { get; init; }
}

internal static class DataProtectionKeyRotation
{
    internal const string ReportPrefix = "ROTATION-REPORT: ";
    internal const string PlatformReason = "data-protection-key-rotation";

    private const string UsersMeUrl = "https://api.mercadopago.com/users/me";
    private const int MaxCompareAndSwapAttempts = 5;
    private static readonly TimeSpan MercadoPagoTimeout = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions ReportJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static readonly IReadOnlyList<ProtectedColumn> Columns =
    [
        new("mercadoPagoAccessTokenEncrypted", nameof(StoreSettings.MercadoPagoAccessTokenEncrypted), r => r.AccessToken, s => s.MercadoPagoAccessTokenEncrypted),
        new("mercadoPagoWebhookSecretEncrypted", nameof(StoreSettings.MercadoPagoWebhookSecretEncrypted), r => r.WebhookSecret, s => s.MercadoPagoWebhookSecretEncrypted),
        new("mercadoPagoRefreshTokenEncrypted", nameof(StoreSettings.MercadoPagoRefreshTokenEncrypted), r => r.RefreshToken, s => s.MercadoPagoRefreshTokenEncrypted),
        new("federationApiKeyEncrypted", nameof(StoreSettings.FederationApiKeyEncrypted), r => r.FederationApiKey, s => s.FederationApiKeyEncrypted),
    ];

    internal static async Task<int> RunAsync(
        WebApplication app,
        DataProtectionKeyRotationCommand command,
        TextWriter stdout,
        TextWriter stderr,
        DataProtectionKeyRotationSeams? seams = null)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        Console.SetOut(stderr);
        Console.SetError(stderr);
        DataProtectionKeyRotationReport report;
        try
        {
            report = await ExecuteAsync(app.Services, command, seams);
        }
        catch (Exception ex)
        {
            await stderr.WriteLineAsync(ex.ToString());
            report = Failed(command, ex);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        await stdout.WriteLineAsync(ReportPrefix + JsonSerializer.Serialize(report, ReportJson));
        await stdout.FlushAsync();
        return report.ExitCode;
    }

    internal static async Task<DataProtectionKeyRotationReport> ExecuteAsync(
        IServiceProvider services,
        DataProtectionKeyRotationCommand command,
        DataProtectionKeyRotationSeams? seams = null)
    {
        var report = new DataProtectionKeyRotationReport
        {
            Phase = command.Name,
            GeneratedAtUtc = Format(DateTimeOffset.UtcNow),
        };
        await using var scope = services.CreateAsyncScope();
        foreach (var validator in scope.ServiceProvider.GetServices<IStartupValidator>())
        {
            validator.Validate();
        }

        var options = scope.ServiceProvider.GetRequiredService<IOptions<DataProtectionStoreOptions>>().Value;
        report.KeyDirectory = options.FileSystemPath;
        report.CertificateConfigured = options.HasCertificate;
        if (string.IsNullOrWhiteSpace(options.FileSystemPath))
        {
            throw new InvalidOperationException(
                "DataProtection:FileSystemPath is not configured: the key ring is not persisted, so there is nothing to rotate.");
        }

        var keyManagement = scope.ServiceProvider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
        if (keyManagement.AutoGenerateKeys)
        {
            throw new InvalidOperationException(
                "The key rotation must not let Data Protection write a key on its own: configure KeyManagementOptions.AutoGenerateKeys to false in its host.");
        }

        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(DataProtectionKeyRotation).FullName!);
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using var platform = tenant.RunAsPlatform(PlatformReason);
        var phase = new Phase(
            report,
            command,
            logger,
            scope.ServiceProvider.GetRequiredService<PosDbContext>(),
            scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>(),
            scope.ServiceProvider.GetRequiredService<IKeyManager>(),
            keyManagement,
            scope.ServiceProvider,
            seams);
        await phase.RunAsync();
        logger.LogInformation(
            "Data Protection key rotation {Phase}: {Outcome}; this process protects with {ProtectingKeyId}; exit code {ExitCode}",
            command.Name, report.Outcome, report.ProtectingKeyId ?? "none", report.ExitCode);
        return report;
    }

    private static DataProtectionKeyRotationReport Failed(DataProtectionKeyRotationCommand command, Exception ex) =>
        new()
        {
            Phase = command.Name,
            Outcome = "failed",
            ExitCode = 1,
            GeneratedAtUtc = Format(DateTimeOffset.UtcNow),
            Error = new RotationError(ex.GetType().Name, ex.Message),
        };

    private sealed class Phase(
        DataProtectionKeyRotationReport report,
        DataProtectionKeyRotationCommand command,
        ILogger logger,
        PosDbContext context,
        IStoreCredentialProtector protector,
        IKeyManager keyManager,
        KeyManagementOptions keyManagement,
        IServiceProvider services,
        DataProtectionKeyRotationSeams? seams)
    {
        private Ring _ring = null!;
        private ProtectingKey _protecting = new(null, AtRestProtection.Unknown);

        internal async Task RunAsync()
        {
            var state = await ReadStateAsync();
            Apply(state);
            switch (command.Phase)
            {
                case DataProtectionKeyRotationPhase.Create:
                    RunCreate();
                    break;
                case DataProtectionKeyRotationPhase.Reprotect:
                    await RunReprotectAsync(state);
                    break;
                case DataProtectionKeyRotationPhase.Verify:
                    await RunVerifyAsync(state);
                    break;
                default:
                    report.Outcome = "inspected";
                    report.ExitCode = 0;
                    break;
            }

            report.ProtectingKeyId = _protecting.Id;
            report.ProtectingKeyAtRest = _protecting.AtRest;
            report.ClearKeyIds = _ring.ClearFiles
                .Where(k => k.Id is not null)
                .Select(k => k.Id!.Value.ToString("D"))
                .ToList();
            report.Keys = _ring.Keys.Select(ToReportKey).ToList();
            report.UnloadedKeyFiles = _ring.Unloaded.ToList();
        }

        private void RunCreate()
        {
            report.NewKeyLifetimeDays = (int)keyManagement.NewKeyLifetime.TotalDays;

            if (_protecting.AtRest == AtRestProtection.Certificate && _ring.ClearFiles.Count == 0)
            {
                report.Outcome = "nothingToDo";
                report.ExitCode = 0;
                return;
            }

            if (!report.CertificateConfigured)
            {
                logger.LogWarning(
                    "The key rotation does not create a key: DataProtection:CertificatePath is not configured, so the key would be written in the clear");
                report.Outcome = "certificateMissing";
                report.ExitCode = 1;
                return;
            }

            var reusable = ReusableKey(_ring, _protecting, DateTimeOffset.UtcNow);

            if (reusable is not null)
            {
                report.ReusedKeyId = reusable.Id.ToString("D");
                report.Outcome = "reused";
            }
            else
            {
                var now = DateTimeOffset.UtcNow;
                var created = keyManager.CreateNewKey(now, now + keyManagement.NewKeyLifetime);
                logger.LogInformation(
                    "The key rotation created the key {KeyId}, which expires at {Expires}", created.KeyId, created.ExpirationDate);
                report.CreatedKeyId = created.KeyId.ToString("D");
                report.Outcome = "created";
                _ring = Ring.Read(keyManager, report.KeyDirectory!);
            }

            report.ExitCode = 0;
        }

        private static RingKey? ReusableKey(Ring ring, ProtectingKey protecting, DateTimeOffset now)
        {
            var candidates = ring.Keys
                .Where(k => !k.Revoked && k.Expires > now && k.Activated <= now && k.AtRest == AtRestProtection.Certificate);
            var current = ring.Find(protecting.Id);
            if (current is not null && candidates.Contains(current))
            {
                return current;
            }

            var protectingActivation = current?.Activated ?? DateTimeOffset.MinValue;
            return candidates
                .Where(k => k.Activated > protectingActivation)
                .OrderByDescending(k => k.Activated)
                .ThenBy(k => k.Id)
                .FirstOrDefault();
        }

        private async Task RunReprotectAsync(State state)
        {
            report.Retire = !command.NoRetire;

            if (!report.CertificateConfigured)
            {
                logger.LogWarning(
                    "The key rotation does not re-protect anything: DataProtection:CertificatePath is not configured, so a value would be protected with a key written in the clear");
                report.Outcome = "certificateMissing";
                report.ExitCode = 1;
                return;
            }

            if (_protecting.Id is null)
            {
                logger.LogWarning("The key rotation found no key to protect with: the ring has no key that can protect");
                report.Outcome = "noProtectingKey";
                report.ExitCode = 1;
                return;
            }

            var protectingKey = _ring.Find(_protecting.Id);
            if (protectingKey is null || protectingKey.Revoked || !IsActive(protectingKey, DateTimeOffset.UtcNow))
            {
                logger.LogWarning(
                    "The key {ProtectingKeyId} that protects new values in this process cannot protect now: run create, then cut over to a colour that loads the new key",
                    _protecting.Id);
                report.Outcome = "protectingKeyNotActive";
                report.ExitCode = 1;
                return;
            }

            if (_protecting.AtRest != AtRestProtection.Certificate)
            {
                logger.LogWarning(
                    "The key that protects new values in this process is {AtRest} at rest: the API that loads the new key has to be the one that re-protects, so cut over to it and run reprotect there",
                    _protecting.AtRest);
                report.Outcome = "protectingKeyNotProtectedAtRest";
                report.ExitCode = 1;
                return;
            }

            var reprotected = 0;
            var retries = 0;
            var failures = new List<ProtectedValueFailure>();
            foreach (var row in state.Rows)
            {
                foreach (var column in Columns)
                {
                    var value = column.Read(row);
                    if (string.IsNullOrWhiteSpace(value) || NamesProtectingKey(value))
                    {
                        continue;
                    }

                    var result = await ReprotectValueAsync(row, column, value);
                    if (result.Updated)
                    {
                        reprotected++;
                        if (result.Attempts > 1)
                        {
                            retries++;
                        }
                    }
                    else if (result.Failure is { } failure)
                    {
                        failures.Add(new ProtectedValueFailure(row.StoreId.ToString("D"), column.ReportName, failure));
                        logger.LogWarning(
                            "The key rotation did not re-protect {Column} of store {StoreId}: {Reason}",
                            column.ColumnName, row.StoreId, failure);
                    }
                }
            }

            _ring = Ring.Read(keyManager, report.KeyDirectory!);
            var after = await VerifyStoredValuesAsync(await LoadRowsAsync(context));
            Apply(after);
            report.Reprotected = reprotected;
            report.CompareAndSwapRetries = retries;

            if (after.Failures.Count > 0)
            {
                logger.LogWarning(
                    "The key rotation re-protected {Reprotected} value(s) and left {Failures} value(s) that do not decrypt with a key protected at rest; nothing was deleted",
                    reprotected, after.Failures.Count);
                report.Outcome = "notVerified";
                report.Verified = false;
                report.ExitCode = 1;
                return;
            }

            report.Verified = true;
            if (report.Retire == true)
            {
                report.RemovedFiles = RetireClearFiles(after.NamedKeyIds);
            }

            report.ClearKeysLeft = _ring.ClearFiles
                .Where(k => k.Id is not null)
                .Select(k => k.Id!.Value.ToString("D"))
                .ToList();
            report.Outcome = reprotected == 0 ? "alreadyOnProtectingKey" : "reprotected";
            report.ExitCode = 0;
        }

        private async Task RunVerifyAsync(State state)
        {
            report.Verified = state.Verification.Failures.Count == 0
                && _protecting.Id is not null
                && _protecting.AtRest == AtRestProtection.Certificate
                && _ring.Find(_protecting.Id) is { } verifiedKey
                && IsActive(verifiedKey, DateTimeOffset.UtcNow);
            report.Outcome = report.Verified == true ? "verified" : "notVerified";
            report.ExitCode = report.Verified == true ? 0 : 1;

            report.MercadoPago = command.SkipMercadoPago
                ? new MercadoPagoVerification { Checked = false, Skipped = true }
                : await VerifyMercadoPagoAsync(state.Rows);
            report.Antiforgery = await VerifyAntiforgeryAsync();
        }

        private async Task<State> ReadStateAsync()
        {
            State? state = null;
            await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync();
                await context.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY");
                var ring = Ring.Read(keyManager, report.KeyDirectory!);
                var protecting = await ResolveProtectingKeyAsync(ring);
                var rows = await LoadRowsAsync(context);
                var verification = await VerifyStoredValuesAsync(ring, protecting, rows);
                await transaction.CommitAsync();
                state = new State(ring, protecting, rows, verification);
            });
            return state!;
        }

        private void Apply(State state)
        {
            _ring = state.Ring;
            _protecting = state.Protecting;
            Apply(state.Verification);
            logger.LogInformation(
                "The ring holds {Keys} key(s) and {Clear} in the clear; this process protects with {ProtectingKeyId}, {AtRest} at rest",
                state.Ring.Keys.Count, state.Ring.ClearFiles.Count, _protecting.Id ?? "none", _protecting.AtRest);
        }

        private void Apply(Verification verification)
        {
            report.Values = verification.Summary;
            report.Failures = verification.Failures;
            report.ClearKeysStillNamed = _ring.ClearFiles
                .Where(k => k.Id is not null && verification.NamedKeyIds.Contains(k.Id.Value))
                .Select(k => k.Id!.Value.ToString("D"))
                .ToList();
        }

        private async Task<Verification> VerifyStoredValuesAsync(List<StoredCredentials> rows) =>
            await VerifyStoredValuesAsync(_ring, _protecting, rows);

        private async Task<ProtectingKey> ResolveProtectingKeyAsync(Ring ring)
        {
            string payload;
            try
            {
                payload = await protector.EncryptAsync("rotation-probe-" + Guid.NewGuid().ToString("N"));
            }
            catch (Exception ex) when (ex is InvalidOperationException or CryptographicException)
            {
                logger.LogWarning(ex, "Nothing can be protected in this process: the ring has no key that can protect");
                return new ProtectingKey(null, AtRestProtection.Unknown);
            }

            return ProtectedPayloadHeader.TryReadKeyId(payload, out var keyId)
                ? new ProtectingKey(keyId.ToString("D"), ring.AtRestOf(keyId))
                : new ProtectingKey(null, AtRestProtection.Unknown);
        }

        private bool NamesProtectingKey(string value) =>
            ProtectedPayloadHeader.TryReadKeyId(value, out var keyId)
            && string.Equals(keyId.ToString("D"), _protecting.Id, StringComparison.Ordinal);

        private async Task<ReprotectResult> ReprotectValueAsync(StoredCredentials row, ProtectedColumn column, string value)
        {
            var current = value;
            for (var attempt = 1; ; attempt++)
            {
                string replacement;
                try
                {
                    var plaintext = await protector.DecryptAsync(current);
                    replacement = await protector.EncryptAsync(plaintext);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(
                        "A stored value of store {StoreId} in {Column} does not decrypt in the key rotation ({ExceptionType})",
                        row.StoreId, column.ColumnName, ex.GetType().Name);
                    return new ReprotectResult(false, attempt, "doesNotDecrypt");
                }

                if (seams?.BeforeCompareAndSwap is { } beforeCompareAndSwap)
                {
                    await beforeCompareAndSwap(row.SettingsId, column.ColumnName);
                }

                int updated;
                try
                {
                    updated = await context.Database.ExecuteSqlRawAsync(
                        CompareAndSwapSql(column),
                        [
                            new NpgsqlParameter("replacement", replacement),
                            new NpgsqlParameter("id", row.SettingsId),
                            new NpgsqlParameter("expected", current),
                        ]);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "The compare-and-swap of the key rotation failed on {Column}", column.ColumnName);
                    return new ReprotectResult(false, attempt, "updateFailed");
                }

                if (updated == 1)
                {
                    return new ReprotectResult(true, attempt, null);
                }

                var latestRow = await LoadRowAsync(context, row.SettingsId);
                var latest = latestRow is null ? null : column.Read(latestRow);
                if (string.IsNullOrWhiteSpace(latest) || NamesProtectingKey(latest))
                {
                    return new ReprotectResult(false, attempt, null);
                }

                if (attempt >= MaxCompareAndSwapAttempts)
                {
                    return new ReprotectResult(false, attempt, "compareAndSwapGaveUp");
                }

                current = latest;
            }
        }

        private async Task<Verification> VerifyStoredValuesAsync(Ring ring, ProtectingKey protecting, List<StoredCredentials> rows)
        {
            var summary = new ProtectedValueSummary();
            var failures = new List<ProtectedValueFailure>();
            var named = new HashSet<Guid>();
            foreach (var row in rows)
            {
                foreach (var column in Columns)
                {
                    var value = column.Read(row);
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        continue;
                    }

                    var counts = column.Counts(summary);
                    counts.NonEmpty++;
                    summary.Total.NonEmpty++;

                    if (!ProtectedPayloadHeader.TryReadKeyId(value, out var keyId))
                    {
                        Count(counts, summary.Total, "unparseable");
                        failures.Add(new ProtectedValueFailure(row.StoreId.ToString("D"), column.ReportName, "unparseable"));
                        continue;
                    }

                    Count(counts, summary.Total, keyId.ToString("D"));
                    named.Add(keyId);
                    if (string.Equals(keyId.ToString("D"), protecting.Id, StringComparison.Ordinal))
                    {
                        counts.OnProtectingKey++;
                        summary.Total.OnProtectingKey++;
                    }

                    try
                    {
                        await protector.DecryptAsync(value);
                        counts.Decrypt++;
                        summary.Total.Decrypt++;
                    }
                    catch (Exception)
                    {
                        failures.Add(new ProtectedValueFailure(row.StoreId.ToString("D"), column.ReportName, "doesNotDecrypt"));
                        continue;
                    }

                    var atRest = ring.AtRestOf(keyId);
                    if (atRest == AtRestProtection.Certificate)
                    {
                        counts.OnCertificateKeys++;
                        summary.Total.OnCertificateKeys++;
                    }
                    else
                    {
                        failures.Add(new ProtectedValueFailure(
                            row.StoreId.ToString("D"),
                            column.ReportName,
                            atRest == AtRestProtection.Clear ? "namesClearKey" : "namesUnknownKey"));
                    }
                }
            }

            return new Verification(summary, Summarize(failures), named);
        }

        private static string CompareAndSwapSql(ProtectedColumn column)
        {
            if (column.ColumnName.Length == 0 || !column.ColumnName.All(char.IsAsciiLetter))
            {
                throw new InvalidOperationException("The name of a protected column is not a plain identifier.");
            }

            return string.Concat(
                "UPDATE \"StoreSettings\" SET \"", column.ColumnName,
                "\" = @replacement WHERE \"Id\" = @id AND \"", column.ColumnName, "\" = @expected");
        }

        private static void Count(ProtectedValueCounts counts, ProtectedValueCounts total, string keyId)
        {
            counts.KeyIds[keyId] = counts.KeyIds.GetValueOrDefault(keyId) + 1;
            total.KeyIds[keyId] = total.KeyIds.GetValueOrDefault(keyId) + 1;
        }

        private async Task<MercadoPagoVerification> VerifyMercadoPagoAsync(List<StoredCredentials> rows)
        {
            var checks = new List<MercadoPagoStoreCheck>();
            using var client = new HttpClient(seams?.MercadoPagoHandler ?? new SocketsHttpHandler()) { Timeout = MercadoPagoTimeout };
            foreach (var row in rows.Where(r => r.MercadoPagoEnabled && !string.IsNullOrWhiteSpace(r.AccessToken)))
            {
                string token;
                try
                {
                    token = await protector.DecryptAsync(row.AccessToken!);
                }
                catch (Exception)
                {
                    checks.Add(new MercadoPagoStoreCheck(row.StoreId.ToString("D"), null, null, "doesNotDecrypt"));
                    continue;
                }

                checks.Add(await AskMercadoPagoAsync(client, row, token));
            }

            return new MercadoPagoVerification { Checked = true, Skipped = false, Stores = checks };
        }

        private static async Task<MercadoPagoStoreCheck> AskMercadoPagoAsync(HttpClient client, StoredCredentials row, string token)
        {
            var storeId = row.StoreId.ToString("D");
            using var request = new HttpRequestMessage(HttpMethod.Get, UsersMeUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            try
            {
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                var status = (int)response.StatusCode;
                if (!response.IsSuccessStatusCode)
                {
                    return new MercadoPagoStoreCheck(storeId, status, null, null);
                }

                var answered = ReadAnsweredId(await response.Content.ReadAsStringAsync());
                if (answered is null)
                {
                    return new MercadoPagoStoreCheck(storeId, status, null, "invalidResponse");
                }

                var stored = new[] { row.MercadoPagoUserId, row.MercadoPagoCollectorId }
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .ToArray();
                var idMatches = stored.Length == 0
                    ? (bool?)null
                    : stored.Any(id => string.Equals(id, answered, StringComparison.Ordinal));
                return new MercadoPagoStoreCheck(storeId, status, idMatches, null);
            }
            catch (Exception ex)
            {
                return new MercadoPagoStoreCheck(storeId, null, null, ex is JsonException ? "invalidResponse" : "requestFailed");
            }
        }

        private static string? ReadAnsweredId(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                if (!document.RootElement.TryGetProperty("id", out var id))
                {
                    return null;
                }

                return id.ValueKind switch
                {
                    JsonValueKind.Number => id.GetRawText(),
                    JsonValueKind.String => id.GetString(),
                    _ => null,
                };
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private async Task<AntiforgeryVerification> VerifyAntiforgeryAsync()
        {
            if (services.GetService<IAntiforgery>() is not { } antiforgery)
            {
                return new AntiforgeryVerification(false, null, null);
            }

            string? keyId = null;
            try
            {
                var options = services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
                var issuing = NewRequest(HttpMethod.Get, "/api/account/antiforgery/token");
                var tokens = antiforgery.GetAndStoreTokens(issuing);
                if (ProtectedPayloadHeader.TryReadKeyId(tokens.RequestToken, out var id))
                {
                    keyId = id.ToString("D");
                }

                var validating = NewRequest(HttpMethod.Post, "/api/account/register");
                validating.Request.Headers.Cookie = $"{options.Cookie.Name}={CookieValue(issuing)}";
                validating.Request.Headers[options.HeaderName!] = tokens.RequestToken;
                await antiforgery.ValidateRequestAsync(validating);
                return new AntiforgeryVerification(true, true, keyId);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "An antiforgery token issued in the key rotation did not validate in the same process");
                return new AntiforgeryVerification(true, false, keyId);
            }
        }

        private DefaultHttpContext NewRequest(HttpMethod method, string path)
        {
            var httpContext = new DefaultHttpContext { RequestServices = services };
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("localhost");
            httpContext.Request.Method = method.Method;
            httpContext.Request.Path = path;
            httpContext.Response.Body = new MemoryStream();
            return httpContext;
        }

        private static string CookieValue(DefaultHttpContext httpContext)
        {
            var cookie = httpContext.Response.Headers.SetCookie.ToString();
            var end = cookie.IndexOf(';');
            var value = end < 0 ? cookie : cookie[..end];
            var separator = value.IndexOf('=');
            return separator < 0 ? value : value[(separator + 1)..];
        }

        private List<string> RetireClearFiles(IReadOnlySet<Guid> namedKeyIds)
        {
            var removed = new List<string>();
            var directory = Path.GetFullPath(report.KeyDirectory!);
            foreach (var file in _ring.ClearFiles)
            {
                var path = Ring.FileOf(directory, file.FileName);
                if ((file.Id is { } id && (id.ToString("D") == _protecting.Id || namedKeyIds.Contains(id)))
                    || !path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    || Ring.ReadAtRest(path) != AtRestProtection.Clear)
                {
                    continue;
                }

                File.Delete(path);
                logger.LogInformation(
                    "The key rotation deleted {File}: it held a key in the clear and no stored value names it any more", file.FileName);
                removed.Add(file.FileName);
            }

            _ring = Ring.Read(keyManager, directory);
            return removed;
        }
    }

    private static DataProtectionKeyRotationKey ToReportKey(RingKey key) => new()
    {
        Id = key.Id,
        File = key.FileName,
        CreatedAtUtc = Format(key.Created),
        ActivatedAtUtc = Format(key.Activated),
        ExpiresAtUtc = Format(key.Expires),
        Revoked = key.Revoked,
        AtRest = key.AtRest,
    };

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static ProtectedValueFailureSummary Summarize(List<ProtectedValueFailure> failures) => new()
    {
        Count = failures.Count,
        StoreIds = failures.Select(f => f.StoreId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
        Items = failures,
    };

    private static bool IsActive(RingKey key, DateTimeOffset now) => key.Activated <= now && key.Expires > now;

    private sealed record ProtectingKey(string? Id, string AtRest);

    private sealed record RingKey(
        Guid Id,
        string FileName,
        DateTimeOffset Created,
        DateTimeOffset Activated,
        DateTimeOffset Expires,
        bool Revoked,
        string AtRest);

    private sealed record ClearKeyFile(Guid? Id, string FileName);

    private sealed record Ring(
        IReadOnlyList<RingKey> Keys,
        IReadOnlyList<ClearKeyFile> ClearFiles,
        IReadOnlyList<UnloadedKeyFile> Unloaded)
    {
        internal RingKey? Find(string? id) =>
            Guid.TryParse(id, out var keyId) ? Keys.FirstOrDefault(k => k.Id == keyId) : null;

        internal string AtRestOf(Guid id)
        {
            var key = Keys.FirstOrDefault(k => k.Id == id);
            if (key is not null)
            {
                return key.AtRest;
            }

            var unloaded = Unloaded.FirstOrDefault(u => u.Id == id.ToString("D"));
            return unloaded?.AtRest ?? AtRestProtection.Unknown;
        }

        internal static string FileNameOf(Guid id) => $"key-{id:D}.xml";

        internal static string FileOf(string directory, string fileName) => Path.GetFullPath(Path.Combine(directory, fileName));

        internal static string ReadAtRest(string path)
        {
            try
            {
                var element = XElement.Load(path);
                if (element.Descendants().Any(e => e.Name.LocalName == "masterKey"))
                {
                    return AtRestProtection.Clear;
                }

                return element.Descendants().Any(e => e.Name.LocalName == "encryptedSecret")
                    ? AtRestProtection.Certificate
                    : AtRestProtection.Unknown;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
            {
                return AtRestProtection.Unknown;
            }
        }

        internal static Ring Read(IKeyManager keyManager, string directory)
        {
            var keys = new List<RingKey>();
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in keyManager.GetAllKeys())
            {
                var fileName = FileNameOf(key.KeyId);
                loaded.Add(fileName);
                keys.Add(new RingKey(
                    key.KeyId,
                    fileName,
                    key.CreationDate,
                    key.ActivationDate,
                    key.ExpirationDate,
                    key.IsRevoked,
                    ReadAtRest(FileOf(directory, fileName))));
            }

            var unloaded = new List<UnloadedKeyFile>();
            foreach (var path in Directory.EnumerateFiles(directory, "key-*.xml").Order(StringComparer.Ordinal))
            {
                var fileName = Path.GetFileName(path);
                if (loaded.Contains(fileName))
                {
                    continue;
                }

                unloaded.Add(new UnloadedKeyFile
                {
                    File = fileName,
                    Id = Guid.TryParse(fileName[4..^4], out var id) ? id.ToString("D") : null,
                    AtRest = ReadAtRest(path),
                });
            }

            var clear = keys
                .Where(k => k.AtRest == AtRestProtection.Clear)
                .Select(k => new ClearKeyFile(k.Id, k.FileName))
                .Concat(unloaded
                    .Where(u => u.AtRest == AtRestProtection.Clear)
                    .Select(u => new ClearKeyFile(Guid.TryParse(u.Id, out var id) ? id : null, u.File)))
                .ToList();

            return new Ring(
                keys.OrderBy(k => k.Activated).ThenBy(k => k.Id).ToList(),
                clear,
                unloaded);
        }
    }

    private sealed record StoredCredentials(
        Guid SettingsId,
        Guid StoreId,
        bool MercadoPagoEnabled,
        string? MercadoPagoUserId,
        string? MercadoPagoCollectorId,
        string? AccessToken,
        string? WebhookSecret,
        string? RefreshToken,
        string? FederationApiKey);

    private sealed record ProtectedColumn(
        string ReportName,
        string ColumnName,
        Func<StoredCredentials, string?> Read,
        Func<ProtectedValueSummary, ProtectedValueCounts> Counts);

    private sealed record Verification(
        ProtectedValueSummary Summary,
        ProtectedValueFailureSummary Failures,
        IReadOnlySet<Guid> NamedKeyIds);

    private sealed record ReprotectResult(bool Updated, int Attempts, string? Failure);

    private sealed record State(
        Ring Ring,
        ProtectingKey Protecting,
        List<StoredCredentials> Rows,
        Verification Verification);

    private static System.Linq.Expressions.Expression<Func<StoreSettings, StoredCredentials>> Project() =>
        s => new StoredCredentials(
            s.Id,
            s.StoreId,
            s.MercadoPagoEnabled == true,
            s.MercadoPagoUserId,
            s.MercadoPagoCollectorId,
            s.MercadoPagoAccessTokenEncrypted,
            s.MercadoPagoWebhookSecretEncrypted,
            s.MercadoPagoRefreshTokenEncrypted,
            s.FederationApiKeyEncrypted);

    private static Task<List<StoredCredentials>> LoadRowsAsync(PosDbContext context) =>
        context.StoreSettings.AsNoTracking().Select(Project()).ToListAsync();

    private static Task<StoredCredentials?> LoadRowAsync(PosDbContext context, Guid settingsId) =>
        context.StoreSettings.AsNoTracking().Where(s => s.Id == settingsId).Select(Project()).SingleOrDefaultAsync();
}
