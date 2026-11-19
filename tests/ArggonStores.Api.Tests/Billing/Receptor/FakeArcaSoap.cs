using System.Globalization;
using System.Net;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Receptor;

// Test-only fakes/fixtures for the #1266 ARCA adapter. Everything here is hermetic: no network,
// no Key Vault, no real ARCA credentials. Names are prefixed with Fake/Test on purpose.

internal sealed record FakeArcaRequest(Uri Endpoint, string? SoapAction, string Body);

/// <summary>Test-only <see cref="HttpMessageHandler"/>: records requests and serves canned SOAP.</summary>
internal sealed class FakeArcaHttpHandler : HttpMessageHandler
{
    private readonly Func<FakeArcaRequest, HttpResponseMessage> _respond;

    public FakeArcaHttpHandler(Func<FakeArcaRequest, HttpResponseMessage> respond) => _respond = respond;

    public FakeArcaHttpHandler(Func<FakeArcaRequest, Task<HttpResponseMessage>> respondAsync) =>
        _respond = request => respondAsync(request).GetAwaiter().GetResult();

    public int Calls { get; private set; }

    public List<FakeArcaRequest> Requests { get; } = [];

    public static FakeArcaHttpHandler Ok(string body) => new(_ => Soap(body));

    public static HttpResponseMessage Soap(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/xml"),
        };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Calls++;
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);
        var soapAction = request.Headers.TryGetValues("SOAPAction", out var values)
            ? values.FirstOrDefault()
            : null;
        var record = new FakeArcaRequest(request.RequestUri!, soapAction, body);
        Requests.Add(record);
        return _respond(record);
    }
}

/// <summary>Test-only WSAA/FEParam SOAP fixtures (no real tokens: distinctive fixture values).</summary>
internal static class FakeArcaSoap
{
    public const string FixtureToken = "fixture-token-not-a-secret";
    public const string FixtureSign = "fixture-sign-not-a-secret";

    public static string WsaaLoginResponse(
        DateTimeOffset expiration,
        string token = FixtureToken,
        string sign = FixtureSign,
        bool prefixed = false)
    {
        var expirationText = expiration.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
        var generationText = expiration.AddHours(-12).ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
        var ticketXml = string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><loginTicketResponse version=\"1.0\"><header><source>CN=wsaahomo</source><destination>CN=arggon-arca-test</destination><uniqueId>1</uniqueId><generationTime>",
            generationText,
            "</generationTime><expirationTime>",
            expirationText,
            "</expirationTime></header><credentials><token>",
            SecurityElement.Escape(token),
            "</token><sign>",
            SecurityElement.Escape(sign),
            "</sign></credentials></loginTicketResponse>");

        var prefix = prefixed ? "ns1:" : string.Empty;
        var xmlns = prefixed
            ? "xmlns:ns1=\"http://wsaa.view.sua.dvadac.desein.afip.gov\""
            : "xmlns=\"http://wsaa.view.sua.dvadac.desein.afip.gov\"";
        return string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Header/><soapenv:Body><",
            prefix,
            "loginCmsResponse ",
            xmlns,
            "><",
            prefix,
            "loginCmsReturn>",
            SecurityElement.Escape(ticketXml),
            "</",
            prefix,
            "loginCmsReturn></",
            prefix,
            "loginCmsResponse></soapenv:Body></soapenv:Envelope>");
    }

    /// <summary>SOAP 1.1 fault body — WSAA/WSFEv1 return these together with HTTP 500.</summary>
    public static string SoapFault(string faultString, string? faultCode = "soap:Server") =>
        string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Body><soapenv:Fault><faultcode>",
            SecurityElement.Escape(faultCode ?? "soap:Server"),
            "</faultcode><faultstring>",
            SecurityElement.Escape(faultString),
            "</faultstring></soapenv:Fault></soapenv:Body></soapenv:Envelope>");

    public static string WsaaError(string code, string message) =>
        string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Header/><soapenv:Body><loginCmsResponse xmlns=\"http://wsaa.view.sua.dvadac.desein.afip.gov\"><Errors><Err><Code>",
            SecurityElement.Escape(code),
            "</Code><Msg>",
            SecurityElement.Escape(message),
            "</Msg></Err></Errors></loginCmsResponse></soapenv:Body></soapenv:Envelope>");

    /// <summary>Official-ARCA-shaped rows, all declared as <c>Cmp_Clase=C</c> by default.</summary>
    public static string FeParamResponse(IReadOnlyList<(int Id, string Description)> rows, bool prefixed = false) =>
        FeParamResponseWithClass(
            rows.Select(row => (row.Id, row.Description, (string?)"C")).ToList(),
            prefixed);

    /// <summary>Rows with an explicit <c>Cmp_Clase</c> (null omits the element).</summary>
    public static string FeParamResponseWithClass(
        IReadOnlyList<(int Id, string Description, string? CmpClase)> rows,
        bool prefixed = false)
    {
        var prefix = prefixed ? "ns2:" : string.Empty;
        var xmlns = prefixed
            ? "xmlns:ns2=\"http://ar.gov.afip.dif.FEV1/\""
            : "xmlns=\"http://ar.gov.afip.dif.FEV1/\"";
        var rowXml = new StringBuilder();
        foreach (var (id, description, cmpClase) in rows)
        {
            rowXml.Append("<")
                .Append(prefix)
                .Append("CondicionIvaReceptor><")
                .Append(prefix)
                .Append("Id>")
                .Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("</")
                .Append(prefix)
                .Append("Id><")
                .Append(prefix)
                .Append("Desc>")
                .Append(SecurityElement.Escape(description))
                .Append("</")
                .Append(prefix)
                .Append("Desc>");
            if (cmpClase is not null)
            {
                rowXml.Append("<")
                    .Append(prefix)
                    .Append("Cmp_Clase>")
                    .Append(SecurityElement.Escape(cmpClase))
                    .Append("</")
                    .Append(prefix)
                    .Append("Cmp_Clase>");
            }
            rowXml.Append("</")
                .Append(prefix)
                .Append("CondicionIvaReceptor>");
        }

        return string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Header/><soapenv:Body><",
            prefix,
            "FEParamGetCondicionIvaReceptorResponse ",
            xmlns,
            "><",
            prefix,
            "FEParamGetCondicionIvaReceptorResult><",
            prefix,
            "ResultGet>",
            rowXml.ToString(),
            "</",
            prefix,
            "ResultGet></",
            prefix,
            "FEParamGetCondicionIvaReceptorResult></",
            prefix,
            "FEParamGetCondicionIvaReceptorResponse></soapenv:Body></soapenv:Envelope>");
    }

    public static string FeParamError(string code, string message) =>
        string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Header/><soapenv:Body><FEParamGetCondicionIvaReceptorResponse xmlns=\"http://ar.gov.afip.dif.FEV1/\"><Errors><Err><Code>",
            SecurityElement.Escape(code),
            "</Code><Msg>",
            SecurityElement.Escape(message),
            "</Msg></Err></Errors></FEParamGetCondicionIvaReceptorResponse></soapenv:Body></soapenv:Envelope>");

    /// <summary>Classic XXE probe: a DTD + external entity must be rejected before resolution.</summary>
    public const string XxeProbe =
        "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>"
        + "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Body><probe>&xxe;</probe></soapenv:Body></soapenv:Envelope>";

    public const string Malformed = "<soapenv:Envelope><soapenv:Body><unclosed>";
}

/// <summary>Test-only configured <see cref="ArcaReceptorOptions"/> (enabled + throwaway certificate).</summary>
internal static class ArcaTestOptions
{
    public static ArcaReceptorOptions Valid(Action<ArcaReceptorOptions>? configure = null)
    {
        var options = new ArcaReceptorOptions
        {
            Enabled = true,
            Environment = ArcaReceptorOptions.Homologacion,
            ServiceName = "wsfe",
            Cuit = ArcaTestCertificate.Cuit,
            CertificatePkcs12Base64 = ArcaTestCertificate.Pkcs12Base64,
            CertificatePassword = ArcaTestCertificate.Password,
            CacheTtlSeconds = 3600,
            StaleRetentionSeconds = 86_400,
            FailureBackoffSeconds = 0,
            HttpTimeoutSeconds = 30,
            TicketSigningDigest = "SHA256",
        };
        configure?.Invoke(options);
        return options;
    }
}

/// <summary>Test-only options monitor (mutable reference so tests can change values per call).</summary>
internal sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue { get; set; } = value;

    public T Get(string? name) => CurrentValue;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

/// <summary>Test-only ticket provider with a fixed ticket (no WSAA call).</summary>
internal sealed class FakeArcaTicketProvider : IArcaTicketProvider
{
    public int Calls { get; private set; }

    public ArcaAccessTicket Ticket { get; set; } =
        new(FakeArcaSoap.FixtureToken, FakeArcaSoap.FixtureSign, DateTimeOffset.MaxValue);

    public Task<ArcaAccessTicket> GetTicketAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(Ticket);
    }
}

/// <summary>Test-only self-signed certificate factory (never contains a real ARCA credential).</summary>
internal static class ArcaTestCertificate
{
    public const string Cuit = "20111111112";
    public const string OtherCuit = "27999999994";
    public const string Password = "test-only-p12-password";

    private static readonly Lazy<string> Pkcs12Base64Lazy = new(() => Convert.ToBase64String(CreatePkcs12()));

    /// <summary>Base64 PKCS#12 of a throwaway test certificate (password <see cref="Password"/>).</summary>
    public static string Pkcs12Base64 => Pkcs12Base64Lazy.Value;

    public static X509Certificate2 Create(string? cuit = Cuit)
    {
        using var rsa = RSA.Create(2048);
        var subject = cuit is null
            ? "CN=arggon-arca-test, O=ArggonStores"
            : $"CN=arggon-arca-test CUIT {cuit}, O=ArggonStores";
        var request = new CertificateRequest(
            subject,
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));
        using var created = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30));
        return X509CertificateLoader.LoadPkcs12(
            created.Export(X509ContentType.Pkcs12),
            null,
            X509KeyStorageFlags.EphemeralKeySet);
    }

    public static byte[] CreatePkcs12(string? cuit = Cuit)
    {
        using var certificate = Create(cuit);
        return certificate.Export(X509ContentType.Pkcs12, Password);
    }
}
