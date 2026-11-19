using System.Net;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266: WSAA <c>loginCms</c> SOAP client — envelope shape, escaped-ticket parsing,
/// namespace-tolerance, error mapping and failure modes. Hermetic via a fake HTTP handler.
/// </summary>
public class ArcaWsaaClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 15, 0, 0, TimeSpan.Zero);

    private static (ArcaWsaaClient Client, FakeArcaHttpHandler Handler) NewClient(
        Func<FakeArcaRequest, HttpResponseMessage> respond,
        ArcaReceptorOptions? options = null)
    {
        var handler = new FakeArcaHttpHandler(respond);
        var client = new ArcaWsaaClient(
            new ArcaSoapHttpClient(new HttpClient(handler)),
            new TestOptionsMonitor<ArcaReceptorOptions>(options ?? ArcaTestOptions.Valid()),
            NullLogger<ArcaWsaaClient>.Instance);
        return (client, handler);
    }

    [Fact]
    public async Task Login_ParsesEscapedTicketTokenSignAndExpiration()
    {
        var expiration = Now.AddHours(12);
        var (client, handler) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaLoginResponse(expiration, token: "token-abc", sign: "sign-def")));

        var ticket = await client.LoginAsync("c29tZS1jbXM=");

        Assert.Equal("token-abc", ticket.Token);
        Assert.Equal("sign-def", ticket.Sign);
        Assert.Equal(expiration, ticket.ExpirationTime);
        Assert.Single(handler.Requests);
        Assert.Equal(ArcaReceptorOptions.HomologacionLoginEndpoint, handler.Requests[0].Endpoint.AbsoluteUri);
        Assert.Contains("<soapenv:Envelope", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("<wsaa:loginCms>", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("c29tZS1jbXM=", handler.Requests[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_IsNamespaceTolerant()
    {
        var expiration = Now.AddHours(12);
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaLoginResponse(expiration, prefixed: true)));

        var ticket = await client.LoginAsync("c29tZS1jbXM=");

        Assert.Equal(FakeArcaSoap.FixtureToken, ticket.Token);
        Assert.Equal(expiration, ticket.ExpirationTime);
    }

    [Fact]
    public async Task Login_SoapFault_ThrowsSanitizedServiceException()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaError("500", "CUIT inexistente")));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("500", error.Message, StringComparison.Ordinal);
        Assert.Contains("ARCA returned an error", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_AlreadyHasTicketError_IsTypedForCacheReuse()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaError("601", "El CEE ya posee un TA valido para el acceso al WSN solicitado")));

        await Assert.ThrowsAsync<ArcaTicketAlreadyValidException>(() => client.LoginAsync("c29tZS1jbXM="));
    }

    [Fact]
    public async Task Login_ErrorDetail_RedactsTokenAndSign()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaError("601", "rechazo token=SUPERSECRET sign=OTHERSECRET")));

        var error = await Assert.ThrowsAsync<ArcaTicketAlreadyValidException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.DoesNotContain("SUPERSECRET", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("OTHERSECRET", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_MalformedXml_ThrowsServiceException_WithoutEchoingBody()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.Malformed));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("malformed or unsafe XML", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("<soapenv:Envelope", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_XxeProbe_IsRejected()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(FakeArcaSoap.XxeProbe));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.IsType<System.Xml.XmlException>(error.InnerException);
        Assert.DoesNotContain("root:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_HttpError_ThrowsServiceException_WithStatusOnly()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            "<html>gateway</html>",
            HttpStatusCode.BadGateway));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("502", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("gateway", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_Http500WithSoapFault_SurfacesSanitizedFaultText()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.SoapFault("Certificado no autorizado para el servicio wsfe"),
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaFaultException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("ARCA fault 500", error.Message, StringComparison.Ordinal);
        Assert.Contains("Certificado no autorizado para el servicio wsfe", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("<soapenv", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_Http500Fault_RedactsTokenAndSignValues()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.SoapFault("rechazo token=WSAA-FAULT-TOKEN sign=WSAA-FAULT-SIGN"),
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaFaultException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("[redacted]", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("WSAA-FAULT-TOKEN", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("WSAA-FAULT-SIGN", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_Http500FaultAlreadyHasTicket_IsTypedForCacheReuse()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.SoapFault("El CEE ya posee un TA valido para el acceso al WSN solicitado"),
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaTicketAlreadyValidException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.IsType<ArcaFaultException>(error.InnerException);
    }

    [Fact]
    public async Task Login_Http500Fault_MasksCuitLikeNumbers()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.SoapFault("CUIT 20111111112 no autorizado para el servicio"),
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaFaultException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.DoesNotContain("20111111112", error.Message, StringComparison.Ordinal);
        Assert.Contains("[redacted-cuit]", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_Http500MalformedBody_FallsBackToStatusOnly()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(
            "<html>gateway exploded</html>",
            HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("HTTP 500", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("gateway exploded", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_Http500EmptyBody_FallsBackToStatusOnly()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(string.Empty, HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("HTTP 500", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_Timeout_ThrowsTimedOutServiceException()
    {
        var (client, _) = NewClient(_ => throw new TaskCanceledException("simulated HttpClient timeout"));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("timed out", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_ResponseOverSizeLimit_FailsClosed()
    {
        var oversized = new string('x', 1_048_577);
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(oversized));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("size limit", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("xxx", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_EmptyBody_ThrowsServiceException()
    {
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(string.Empty));

        await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));
    }

    [Fact]
    public async Task Login_ResponseWithoutLoginCmsReturn_ThrowsServiceException()
    {
        const string body =
            "<?xml version=\"1.0\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\">"
            + "<soapenv:Body><loginCmsResponse xmlns=\"http://wsaa.view.sua.dvadac.desein.afip.gov\"/></soapenv:Body></soapenv:Envelope>";
        var (client, _) = NewClient(_ => FakeArcaHttpHandler.Soap(body));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => client.LoginAsync("c29tZS1jbXM="));

        Assert.Contains("loginCmsReturn", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_NoSecretsInLogs()
    {
        var handler = new FakeArcaHttpHandler(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaLoginResponse(Now.AddHours(12), token: "LOG-TOKEN-SECRET", sign: "LOG-SIGN-SECRET")));
        var logger = new CapturingLogger<ArcaWsaaClient>();
        var client = new ArcaWsaaClient(
            new ArcaSoapHttpClient(new HttpClient(handler)),
            new TestOptionsMonitor<ArcaReceptorOptions>(ArcaTestOptions.Valid()),
            logger);

        var ticket = await client.LoginAsync("c29tZS1jbXM=");

        Assert.Equal("LOG-TOKEN-SECRET", ticket.Token);
        Assert.All(logger.Entries, entry =>
        {
            Assert.DoesNotContain("LOG-TOKEN-SECRET", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("LOG-SIGN-SECRET", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(ArcaTestCertificate.Password, entry.Message, StringComparison.Ordinal);
        });
    }
}
