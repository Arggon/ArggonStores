using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// Authorized read-only homologación smoke (task-1266 Q1 option b). <b>Never runs in CI:</b> it is
/// a no-op unless <c>ARCA_HOM_SMOKE=1</c> is exported, refuses to run when CI markers are set, and
/// only calls <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> (no FECAESolicitar, no CAE, no
/// numbering). The certificate comes from the operator's environment/Key Vault export
/// (<c>kv-arggon-arca-hom</c> secret <c>arggonstoreshomo</c>); the issuer CUIT is supplied at run
/// time and never committed. Output records only <c>Id</c>/<c>Desc</c>/<c>Cmp_Clase</c> — never
/// Token/Sign, the certificate, its password or the full SOAP body.
/// <para>
/// Run (outside CI, after the Lead/Gonzalo authorization):
/// <code>
/// ARCA_HOM_SMOKE=1 ARCA_HOM_CUIT=&lt;cuit&gt; ARCA_HOM_CERT_PATH=/secure/hom.p12 \
/// ARCA_HOM_CERT_PASSWORD=... \
/// dotnet test tests/ArggonStores.Api.Tests --filter "Category=ArcaSmoke" -v n
/// </code>
/// or set <c>ARCA_HOM_CERT_PKCS12_B64</c> instead of the path. Set <c>ARCA_HOM_DIGEST=SHA1</c>
/// to retry with the compatibility digest if WSAA rejects the default SHA-256 CMS. Set
/// <c>ARCA_HOM_ROWS_OUT=/path/rows.csv</c> to persist the observed <c>Id,Desc,Cmp_Clase</c> table
/// (never Token/Sign/certificate/body). Note: WSAA only issues one ticket per service/holder per
/// validity window, so an immediate re-run may answer "ya posee un TA válido" (handled, no loop).
/// </para>
/// </summary>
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
            return; // CI / normal suite: no-op, no network.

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

        // Record the observed table for the audit evidence when asked (Id/Desc/Cmp_Clase only —
        // never Token/Sign, certificate, password or the SOAP body).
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
