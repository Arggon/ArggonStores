using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace ArggonStores.Tests.Billing.Receptor;























[Trait("Category", "ArcaSmoke")]
public class ArcaHomologacionSmokeTests
{
    private const string SmokeFlag = "ARCA_HOM_SMOKE";
    private const string CuitVariable = "ARCA_HOM_CUIT";
    private const string CertificatePathVariable = "ARCA_HOM_CERT_PATH";
    private const string CertificatePasswordVariable = "ARCA_HOM_CERT_PASSWORD";
    private const string CertificateBase64Variable = "ARCA_HOM_CERT_PKCS12_B64";
    private const string DigestVariable = "ARCA_HOM_DIGEST";
    private const string RowsOutVariable = "ARCA_HOM_ROWS_OUT";

    private readonly ITestOutputHelper _output;

    public ArcaHomologacionSmokeTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task ReadOnly_FEParamGetCondicionIvaReceptor_Homologacion_ReturnsOfficialConditions()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(SmokeFlag), "1", StringComparison.Ordinal))
            return;

        Assert.False(IsContinuousIntegration(),
            "ArcaSmoke must never run in CI; run it locally with explicit authorization.");

        var cuit = RequireEnvironment(CuitVariable);
        var certificateBase64 = Environment.GetEnvironmentVariable(CertificateBase64Variable);
        var certificatePath = Environment.GetEnvironmentVariable(CertificatePathVariable);
        if (string.IsNullOrWhiteSpace(certificateBase64) && string.IsNullOrWhiteSpace(certificatePath))
        {
            throw new InvalidOperationException(
                $"ArcaSmoke needs {CertificateBase64Variable} or {CertificatePathVariable} (for example the Key Vault export of argonstoreshomo).");
        }

        var options = new ArcaReceptorOptions
        {
            Enabled = true,
            Environment = ArcaReceptorOptions.Homologacion,
            ServiceName = "wsfe",
            Cuit = cuit,
            CertificatePkcs12Base64 = certificateBase64,
            CertificatePath = certificatePath,
            CertificatePassword = Environment.GetEnvironmentVariable(CertificatePasswordVariable),
            HttpTimeoutSeconds = 60,
            TicketSigningDigest = Environment.GetEnvironmentVariable(DigestVariable) is { Length: > 0 } digest
                ? digest
                : "SHA256",
        };
        var monitor = new TestOptionsMonitor<ArcaReceptorOptions>(options);
        using var transport = new ArcaSoapHttpClient(new HttpClient { Timeout = TimeSpan.FromSeconds(60) });
        using var certificateProvider = new ArcaCertificateProvider(monitor, NullLogger<ArcaCertificateProvider>.Instance);
        var tickets = new ArcaTicketProvider(
            new ArcaCmsSigner(certificateProvider),
            new ArcaWsaaClient(transport, monitor, NullLogger<ArcaWsaaClient>.Instance),
            monitor,
            TimeProvider.System,
            NullLogger<ArcaTicketProvider>.Instance);
        var client = new ArcaFeParamClient(transport, tickets, monitor, NullLogger<ArcaFeParamClient>.Instance);

        var rows = await client.GetCondicionIvaReceptorAsync();
        var entries = ArcaReceptorConditionSource.MapRows(rows, options, logger: null);

        foreach (var row in rows.OrderBy(row => row.Id))
            _output.WriteLine($"Id={row.Id} Cmp_Clase={row.CmpClase ?? "<absent>"} Desc={row.Description}");



        var rowsOut = Environment.GetEnvironmentVariable(RowsOutVariable);
        if (!string.IsNullOrWhiteSpace(rowsOut))
        {
            var csv = new List<string> { "Id,Desc,Cmp_Clase" };
            csv.AddRange(rows
                .OrderBy(row => row.Id)
                .Select(row => $"{row.Id},{Csv(row.Description)},{Csv(row.CmpClase ?? string.Empty)}"));
            await File.WriteAllLinesAsync(rowsOut, csv);
        }

        Assert.NotEmpty(rows);
        Assert.Equal(4, entries.Count);
        Assert.Equal([1, 4, 5, 6], entries.Select(entry => entry.CondicionIvaReceptorId).Order().ToArray());
        Assert.All(
            entries,
            entry => Assert.True(ReceptorDocRules.IsKnownKey(entry.Key), $"Unexpected receptor key {entry.Key}"));
    }

    private static string RequireEnvironment(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"ArcaSmoke requires {variable} to be set (never commit it).");
        return value;
    }

    private static string Csv(string value) =>
        value.Contains(',', StringComparison.Ordinal) || value.Contains('"', StringComparison.Ordinal)
            ? string.Concat("\"", value.Replace("\"", "\"\"", StringComparison.Ordinal), "\"")
            : value;

    private static bool IsContinuousIntegration() =>
        string.Equals(Environment.GetEnvironmentVariable("TF_BUILD"), "true", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase)
        || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
}
