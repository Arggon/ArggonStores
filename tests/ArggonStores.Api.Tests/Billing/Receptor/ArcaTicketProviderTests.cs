using System.Text;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266: WSAA ticket cache/single-flight/refresh and "ya posee un TA válido" handling, with a
/// self-signed throwaway certificate and a fake HTTP handler. Hermetic (no ARCA endpoint).
/// </summary>
public class ArcaTicketProviderTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 12, 15, 0, 0, TimeSpan.Zero);

    private static (ArcaTicketProvider Provider, FakeArcaHttpHandler Handler, FakeTimeProvider Time, TestOptionsMonitor<ArcaReceptorOptions> Options)
        NewProvider(
            Func<FakeArcaRequest, HttpResponseMessage> respond,
            Action<ArcaReceptorOptions>? configure = null)
    {
        var options = ArcaTestOptions.Valid(configure);
        var monitor = new TestOptionsMonitor<ArcaReceptorOptions>(options);
        var time = new FakeTimeProvider(T0);
        var handler = new FakeArcaHttpHandler(respond);
        var transport = new ArcaSoapHttpClient(new HttpClient(handler));
        var certificates = new ArcaCertificateProvider(monitor, NullLogger<ArcaCertificateProvider>.Instance);
        var signer = new ArcaCmsSigner(certificates);
        var wsaa = new ArcaWsaaClient(transport, monitor, NullLogger<ArcaWsaaClient>.Instance);
        var provider = new ArcaTicketProvider(
            signer,
            wsaa,
            monitor,
            time,
            NullLogger<ArcaTicketProvider>.Instance);
        return (provider, handler, time, monitor);
    }

    private static Func<FakeArcaRequest, HttpResponseMessage> WsaaSuccess(DateTimeOffset expiration) =>
        _ => FakeArcaHttpHandler.Soap(FakeArcaSoap.WsaaLoginResponse(expiration));

    [Fact]
    public async Task GetTicket_Login_Succeeds_AndSignsTheTra()
    {
        var (provider, handler, _, _) = NewProvider(WsaaSuccess(T0.AddHours(12)));

        var ticket = await provider.GetTicketAsync();

        Assert.Equal(FakeArcaSoap.FixtureToken, ticket.Token);
        Assert.Equal(FakeArcaSoap.FixtureSign, ticket.Sign);
        Assert.Equal(T0.AddHours(12), ticket.ExpiresAt);
        Assert.Single(handler.Requests);

        // The request carries a CMS over the TRA; assert the content is the loginTicketRequest.
        var body = handler.Requests[0].Body;
        var start = body.IndexOf("<wsaa:in0>", StringComparison.Ordinal) + "<wsaa:in0>".Length;
        var end = body.IndexOf("</wsaa:in0>", StringComparison.Ordinal);
        Assert.True(start > 0 && end > start);
        var cms = new System.Security.Cryptography.Pkcs.SignedCms();
        cms.Decode(Convert.FromBase64String(body[start..end]));
        var signedContent = Encoding.UTF8.GetString(cms.ContentInfo.Content);
        Assert.Contains("<loginTicketRequest version=\"1.0\">", signedContent, StringComparison.Ordinal);
        Assert.Contains("<service>wsfe</service>", signedContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTicket_ReusesCachedTicket_UntilRefreshMargin()
    {
        var (provider, handler, time, _) = NewProvider(WsaaSuccess(T0.AddHours(12)));

        await provider.GetTicketAsync();
        await provider.GetTicketAsync();
        Assert.Equal(1, handler.Calls);

        // 11 h 45 m: still more than the 10-minute margin left → cached.
        time.Advance(TimeSpan.FromMinutes(705));
        await provider.GetTicketAsync();
        Assert.Equal(1, handler.Calls);

        // 11 h 55 m: inside the margin → one refresh.
        time.Advance(TimeSpan.FromMinutes(10));
        await provider.GetTicketAsync();
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_CapsExpirationAtConfiguredMaxLifetime()
    {
        var (provider, _, _, _) = NewProvider(
            WsaaSuccess(T0.AddHours(30)),
            options => options.TicketMaxLifetimeMinutes = 720);

        var ticket = await provider.GetTicketAsync();

        Assert.Equal(T0.AddHours(12), ticket.ExpiresAt);
    }

    [Fact]
    public async Task GetTicket_WhenWsaaSaysTicketAlreadyExists_ReusesUnexpiredCache()
    {
        var calls = 0;
        var (provider, handler, time, _) = NewProvider(_ =>
        {
            calls++;
            return calls == 1
                ? FakeArcaHttpHandler.Soap(FakeArcaSoap.WsaaLoginResponse(T0.AddHours(12)))
                : FakeArcaHttpHandler.Soap(FakeArcaSoap.WsaaError(
                    "601",
                    "El CEE ya posee un TA valido para el acceso al WSN solicitado"));
        });

        var first = await provider.GetTicketAsync();
        time.Advance(TimeSpan.FromMinutes(715)); // inside the refresh margin, ticket still valid

        var second = await provider.GetTicketAsync();

        Assert.Equal(first.Token, second.Token);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_WhenWsaaReturns500FaultAlreadyHasTicket_ReusesUnexpiredCache()
    {
        var calls = 0;
        var (provider, handler, time, _) = NewProvider(_ =>
        {
            calls++;
            return calls == 1
                ? FakeArcaHttpHandler.Soap(FakeArcaSoap.WsaaLoginResponse(T0.AddHours(12)))
                : FakeArcaHttpHandler.Soap(
                    FakeArcaSoap.SoapFault("El CEE ya posee un TA valido para el acceso al WSN solicitado"),
                    System.Net.HttpStatusCode.InternalServerError);
        });

        var first = await provider.GetTicketAsync();
        time.Advance(TimeSpan.FromMinutes(715)); // inside the refresh margin, ticket still valid

        var second = await provider.GetTicketAsync();

        Assert.Equal(first.Token, second.Token);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_WhenWsaaReturns500FaultAlreadyHasTicket_AndNoCache_RefusesToLoop()
    {
        var (provider, handler, _, _) = NewProvider(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.SoapFault("El CEE ya posee un TA valido"),
            System.Net.HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => provider.GetTicketAsync());

        Assert.Contains("refusing to loop", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_WhenWsaaSaysTicketAlreadyExists_AndNoCache_RefusesToLoop()
    {
        var (provider, handler, _, _) = NewProvider(_ => FakeArcaHttpHandler.Soap(
            FakeArcaSoap.WsaaError("601", "El CEE ya posee un TA valido")));

        var error = await Assert.ThrowsAsync<ArcaServiceException>(() => provider.GetTicketAsync());

        Assert.Contains("refusing to loop", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_CertificateCuitMismatch_FailsClosed_WithoutNetwork()
    {
        var (provider, handler, _, _) = NewProvider(
            WsaaSuccess(T0.AddHours(12)),
            options => options.Cuit = ArcaTestCertificate.OtherCuit);

        await Assert.ThrowsAsync<ArcaConfigurationException>(() => provider.GetTicketAsync());
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_InvalidDigest_FailsClosed_WithoutNetwork()
    {
        var (provider, handler, _, _) = NewProvider(
            WsaaSuccess(T0.AddHours(12)),
            options => options.TicketSigningDigest = "MD5");

        await Assert.ThrowsAsync<ArcaConfigurationException>(() => provider.GetTicketAsync());
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task GetTicket_NoSecretsInLogs()
    {
        var logger = new CapturingLogger<ArcaTicketProvider>();
        var options = ArcaTestOptions.Valid();
        var monitor = new TestOptionsMonitor<ArcaReceptorOptions>(options);
        var time = new FakeTimeProvider(T0);
        var handler = FakeArcaHttpHandler.Ok(FakeArcaSoap.WsaaLoginResponse(
            T0.AddHours(12), token: "PROVIDER-TOKEN-SECRET", sign: "PROVIDER-SIGN-SECRET"));
        var transport = new ArcaSoapHttpClient(new HttpClient(handler));
        var certificates = new ArcaCertificateProvider(monitor, NullLogger<ArcaCertificateProvider>.Instance);
        var provider = new ArcaTicketProvider(
            new ArcaCmsSigner(certificates),
            new ArcaWsaaClient(transport, monitor, NullLogger<ArcaWsaaClient>.Instance),
            monitor,
            time,
            logger);

        var ticket = await provider.GetTicketAsync();

        Assert.Equal("PROVIDER-TOKEN-SECRET", ticket.Token);
        Assert.All(logger.Entries, entry =>
        {
            Assert.DoesNotContain("PROVIDER-TOKEN-SECRET", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("PROVIDER-SIGN-SECRET", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(ArcaTestCertificate.Password, entry.Message, StringComparison.Ordinal);
        });
    }
}
