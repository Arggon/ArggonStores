using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>
/// #1264 / Reviewer M1+M2 — live <see cref="PlatformMercadoPagoClient.GetPreapprovalAsync"/>
/// mapping through a stub <see cref="HttpMessageHandler"/> (not the sandbox fake).
/// </summary>
public class PlatformMercadoPagoClientGetTests
{
    private const string PreapprovalId = "preapproval-unit-1";

    [Fact]
    public async Task GetPreapprovalAsync_BlankInput_ReturnsInvalid_WithoutHttp()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync("  ");

        Assert.IsType<PlatformPreapprovalGetResult.Invalid>(result);
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"id":""}""")]
    [InlineData("""{"id":null,"status":"authorized"}""")]
    public async Task GetPreapprovalAsync_EmptyOrMissingId_ReturnsInvalid(string body)
    {
        var handler = new StubHandler(HttpStatusCode.OK, body);
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        Assert.IsType<PlatformPreapprovalGetResult.Invalid>(result);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http404_ReturnsNotFound()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, """{"message":"not found","status":404}""");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        Assert.IsType<PlatformPreapprovalGetResult.NotFound>(result);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http200WithId_ReturnsFound()
    {
        var handler = new StubHandler(
            HttpStatusCode.OK,
            """{"id":"preapproval-unit-1","status":"authorized","external_reference":"store:abc","auto_recurring":{"transaction_amount":19999,"currency_id":"ARS"}}""");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        var found = Assert.IsType<PlatformPreapprovalGetResult.Found>(result);
        Assert.Equal(PreapprovalId, found.Snapshot.Id);
        Assert.Equal("authorized", found.Snapshot.Status);
        Assert.Equal("store:abc", found.Snapshot.ExternalReference);
        Assert.Equal(19999m, found.Snapshot.AutoRecurringAmount);
        Assert.Equal("ARS", found.Snapshot.CurrencyId);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http500_ThrowsUpstreamNotRateLimited()
    {
        var handler = new StubHandler(HttpStatusCode.InternalServerError, """{"message":"boom","status":500}""");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));
        Assert.Equal(500, ex.StatusCode);
        Assert.False(ex.RateLimited);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http429_ThrowsUpstreamRateLimited()
    {
        var handler = new StubHandler((HttpStatusCode)429, """{"message":"slow down","status":429}""");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));
        Assert.Equal(429, ex.StatusCode);
        Assert.True(ex.RateLimited);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http401_ThrowsRequestException()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, """{"message":"unauthorized","status":401}""");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoRequestException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_Http400ThenEmptyIdGet_ThrowsRequestException()
    {
        var handler = new StubHandler(request =>
        {
            if (request.Method == System.Net.Http.HttpMethod.Put)
            {
                return JsonResponse(HttpStatusCode.BadRequest, """{"message":"cannot cancel","status":400}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"id":"","status":"authorized"}""");
        });
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoRequestException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));
        Assert.Equal(400, ex.StatusCode);
        Assert.True(handler.Calls >= 2);
    }

    private static PlatformMercadoPagoClient CreateSut(HttpMessageHandler handler)
    {
        var mpHttp = new NoRetrySdkHttp(handler);
        return new PlatformMercadoPagoClient(
            Options.Create(new PlatformMercadoPagoOptions
            {
                AccessToken = "APP_USR-unit-token",
                WebhookSecret = "wh",
                UseSandbox = true,
            }),
            new PreapprovalClient(mpHttp),
            new AuthorizedPaymentClient(mpHttp),
            new PaymentClient(mpHttp),
            NullLogger<PlatformMercadoPagoClient>.Instance);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return response;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public int Calls { get; private set; }

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public StubHandler(HttpStatusCode status, string body)
            : this(_ => JsonResponse(status, body))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_respond(request));
        }
    }

    /// <summary>
    /// Wraps <see cref="DefaultHttpClient"/> but forces zero retries so 5xx/429 tests stay fast.
    /// </summary>
    private sealed class NoRetrySdkHttp : IHttpClient
    {
        private readonly DefaultHttpClient _inner;

        public NoRetrySdkHttp(HttpMessageHandler handler) =>
            _inner = new DefaultHttpClient(new HttpClient(handler));

        public Task<MercadoPagoResponse> SendAsync(
            MercadoPagoRequest request,
            IRetryStrategy retryStrategy,
            CancellationToken cancellationToken) =>
            _inner.SendAsync(request, new DefaultRetryStrategy(0), cancellationToken);
    }
}
