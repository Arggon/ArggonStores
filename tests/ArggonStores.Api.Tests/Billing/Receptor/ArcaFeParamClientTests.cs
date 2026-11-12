using System.Net;
using System.Xml;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266: <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> SOAP client — Auth envelope,
/// namespace-tolerant row parsing, XXE safety, ARCA errors and transport failures. Hermetic.
/// </summary>
public class ArcaFeParamClientTests
{
    private static readonly (int Id, string Description)[] OfficialRows =
    [
        (1, "IVA Responsable Inscripto"),
        (4, "IVA Sujeto Exento"),
        (5, "Consumidor Final"),
        (6, "Responsable Monotributo"),
        (7, "Sujeto No Categorizado"),
    ];

    private static (ArcaFeParamClient Client, FakeArcaHttpHandler Handler) NewClient(
        Func<FakeArcaRequest, HttpResponseMessage> respond,
        ArcaReceptorOptions? options = null)
    {
        var handler = new FakeArcaHttpHandler(respond);
        var client = new ArcaFeParamClient(
            new ArcaSoapHttpClient(new HttpClient(handler)),
            new FakeArcaTicketProvider(),
            new TestOptionsMonitor<ArcaReceptorOptions>(options ?? ArcaTestOptions.Valid()),
            NullLogger<ArcaFeParamClient>.Instance);
        return (client, handler);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_SendsAuthEnvelope_ForClaseC()
    {
        var (client, handler) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows)));

        var rows = await client.GetCondicionIvaReceptorAsync();

        Assert.Equal(5, rows.Count);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("http://ar.gov.afip.dif.FEV1/FEParamGetCondicionIvaReceptor", request.SoapAction);
        Assert.Equal(ArcaReceptorOptions.HomologacionFeParamEndpoint, request.Endpoint.AbsoluteUri);
        Assert.Contains("<ar:Token>fixture-token-not-a-secret</ar:Token>", request.Body, StringComparison.Ordinal);
        Assert.Contains("<ar:Sign>fixture-sign-not-a-secret</ar:Sign>", request.Body, StringComparison.Ordinal);
        Assert.Contains($"<ar:Cuit>{ArcaTestCertificate.Cuit}</ar:Cuit>", request.Body, StringComparison.Ordinal);
        Assert.Contains("<ar:ClaseCmp>C</ar:ClaseCmp>", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_ParsesOfficialIdsAndDescriptions()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows)));

        var rows = await client.GetCondicionIvaReceptorAsync();

        Assert.Collection(
            rows,
            row => Assert.Equal((1, "IVA Responsable Inscripto", "C"), (row.Id, row.Description, row.CmpClase)),
            row => Assert.Equal((4, "IVA Sujeto Exento", "C"), (row.Id, row.Description, row.CmpClase)),
            row => Assert.Equal((5, "Consumidor Final", "C"), (row.Id, row.Description, row.CmpClase)),
            row => Assert.Equal((6, "Responsable Monotributo", "C"), (row.Id, row.Description, row.CmpClase)),
            row => Assert.Equal((7, "Sujeto No Categorizado", "C"), (row.Id, row.Description, row.CmpClase)));
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_IsNamespaceTolerant()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.FeParamResponse(OfficialRows, prefixed: true)));

        var rows = await client.GetCondicionIvaReceptorAsync();

        Assert.Equal(5, rows.Count);
        Assert.Equal(1, rows[0].Id);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_DropsMalformedRows_NeverFabricates()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(
        [
            (0, "Consumidor Final"),     // non-positive ID: dropped
            (-3, "IVA Sujeto Exento"),   // negative ID: dropped
            (5, "  "),                   // blank description: dropped
            (6, "Responsable Monotributo"),
        ])));

        var rows = await client.GetCondicionIvaReceptorAsync();

        var row = Assert.Single(rows);
        Assert.Equal(6, row.Id);
        Assert.Equal("Responsable Monotributo", row.Description);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_ArcaError_ThrowsSanitizedServiceException()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.FeParamError("10246", "Falta CondicionIVAReceptorId")));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.Contains("10246", error.Message, StringComparison.Ordinal);
        Assert.Contains("ARCA returned an error", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_ArcaError_RedactsCredentials()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.FeParamError("10246", "token=FEPARAM-SECRET sign=OTHER-SECRET")));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.DoesNotContain("FEPARAM-SECRET", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("OTHER-SECRET", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_ResponseWithoutResult_ThrowsServiceException()
    {
        const string body =
            "<?xml version=\"1.0\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\">"
            + "<soapenv:Body><FEParamGetCondicionIvaReceptorResponse xmlns=\"http://ar.gov.afip.dif.FEV1/\"/>"
            + "</soapenv:Body></soapenv:Envelope>";
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(body));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.Contains("no result element", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_MalformedXml_ThrowsServiceException()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.Malformed));

        await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_XxeProbe_IsRejected_BeforeEntityResolution()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.XxeProbe));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.IsType<XmlException>(error.InnerException);
        Assert.DoesNotContain("root:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_HttpError_ThrowsStatusOnly()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            "secret body that must not surface",
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.Contains("500", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret body", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_Http500WithSoapFault_SurfacesSanitizedFaultText()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.SoapFault("Servicio no disponible, reintente luego"),
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaFaultException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.Contains("ARCA fault 500", error.Message, StringComparison.Ordinal);
        Assert.Contains("Servicio no disponible, reintente luego", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_Timeout_ThrowsTimedOutServiceException()
    {
        var (client, _) = NewClient(_ => throw new TaskCanceledException("simulated timeout"));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.GetCondicionIvaReceptorAsync());

        Assert.Contains("timed out", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCondicionIvaReceptor_MissingCuit_FailsClosed_WithoutNetwork()
    {
        var (client, handler) = NewClient(
            _ => FakeArcaHttpHandler.Soap(FakeArcaSoap.FeParamResponse(OfficialRows)),
            ArcaTestOptions.Valid(options => options.Cuit = "123"));

        await Assert.ThrowsAsync<ArcaConfigurationException>(() => client.GetCondicionIvaReceptorAsync());
        Assert.Equal(0, handler.Calls);
    }
}
