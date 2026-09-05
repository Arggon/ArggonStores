using System.Net;
using System.Text.Json;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Service-level tests for <see cref="CustomerSessionState"/> bootstrap and refresh
/// (openspec add-customer-checkout-profile, tasks 2.1/2.2): a failed bootstrap, a
/// rejected refresh, or a missing antiforgery pair must all degrade to the guest
/// experience; a successful refresh promotes the session and uses /me as the
/// pre-fill source of truth.
/// </summary>
public class CustomerSessionStateTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<(HttpMethod Method, string Endpoint), Func<HttpResponseMessage>> _routes = new();

        public void On(HttpMethod method, string endpoint, Func<HttpResponseMessage> respond) =>
            _routes[(method, endpoint)] = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = (request.Method, request.RequestUri!.AbsolutePath.TrimStart('/'));
            if (_routes.TryGetValue(key, out var respond))
                return Task.FromResult(respond());

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static (CustomerSessionState State, StubHandler Handler) CreateState()
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var logger = Mock.Of<Microsoft.Extensions.Logging.ILogger<CustomerSessionState>>();
        return (new CustomerSessionState(httpClient, JsonOptions, logger), handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object payload) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), System.Text.Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Empty(HttpStatusCode status) => new(status) { Content = new StringContent(string.Empty) };

    private static void RouteHappyRefresh(StubHandler handler, string meEmail = "jane@test.com")
    {
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
            Json(HttpStatusCode.OK, new CustomerRefreshResponse
            {
                AccessToken = "access-token",
                Customer = new CustomerDto { Id = Guid.NewGuid(), Email = meEmail, FullName = "Refresh Payload" }
            }));
    }

    [Fact]
    public async Task Bootstrap_FailedAntiforgery_ContinuesAsGuest()
    {
        var (state, handler) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => Empty(HttpStatusCode.InternalServerError));

        await state.InitializeAsync();

        Assert.False(state.IsAuthenticated);
        Assert.Null(state.Customer);
        Assert.Null(state.AccessToken);
    }

    [Fact]
    public async Task Bootstrap_RefreshRejectedWith401_ContinuesAsGuest()
    {
        var (state, handler) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () => Empty(HttpStatusCode.Unauthorized));

        await state.InitializeAsync();

        Assert.False(state.IsAuthenticated);
        Assert.Null(state.Customer);
        Assert.Null(state.AccessToken);
    }

    [Fact]
    public async Task Bootstrap_EmptyAntiforgeryToken_ContinuesAsGuest()
    {
        var (state, handler) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "", HeaderName = "" }));

        await state.InitializeAsync();

        Assert.False(state.IsAuthenticated);
    }

    [Fact]
    public async Task Bootstrap_Success_PromotesSession_WithMeProfileAsSourceOfTruth()
    {
        var (state, handler) = CreateState();
        RouteHappyRefresh(handler);
        handler.On(HttpMethod.Get, "api/account/me", () =>
            Json(HttpStatusCode.OK, new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane From Me", Phone = "+51 999" }));

        var changed = false;
        state.OnChange += () => changed = true;

        await state.InitializeAsync();

        Assert.True(state.IsAuthenticated);
        Assert.Equal("access-token", state.AccessToken);
        Assert.NotNull(state.Customer);
        Assert.Equal("Jane From Me", state.Customer!.FullName);
        Assert.True(changed);
    }

    [Fact]
    public async Task Bootstrap_MeFails_FallsBackToRefreshPayloadProfile()
    {
        var (state, handler) = CreateState();
        RouteHappyRefresh(handler);
        handler.On(HttpMethod.Get, "api/account/me", () => Empty(HttpStatusCode.InternalServerError));

        await state.InitializeAsync();

        Assert.True(state.IsAuthenticated);
        Assert.NotNull(state.Customer);
        Assert.Equal("Refresh Payload", state.Customer!.FullName);
    }

    [Fact]
    public async Task Bootstrap_IsIdempotent()
    {
        var (state, handler) = CreateState();
        var refreshCalls = 0;
        RouteHappyRefresh(handler);
        handler.On(HttpMethod.Post, "api/account/refresh", () => { refreshCalls++; return Empty(HttpStatusCode.Unauthorized); });

        await state.InitializeAsync();
        await state.InitializeAsync();

        Assert.Equal(1, refreshCalls);
        Assert.False(state.IsAuthenticated);
    }

    [Fact]
    public async Task ApplySignIn_PromotesSession_AndRaisesChange()
    {
        var (state, _) = CreateState();
        var customer = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane Doe" };
        var changed = false;
        state.OnChange += () => changed = true;

        state.ApplySignIn("token", customer);

        Assert.True(state.IsAuthenticated);
        Assert.Equal("token", state.AccessToken);
        Assert.Equal(customer, state.Customer);
        Assert.True(changed);
    }
}
