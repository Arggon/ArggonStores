using System.Net;
using System.Text.Json;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;










public class CustomerSessionStateTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<(HttpMethod Method, string Endpoint), Func<HttpResponseMessage>> _routes = new();


        public List<(HttpMethod Method, string Endpoint)> Requests { get; } = [];

        public List<HttpRequestMessage> Sent { get; } = [];

        public void On(HttpMethod method, string endpoint, Func<HttpResponseMessage> respond) =>
            _routes[(method, endpoint)] = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = (request.Method, request.RequestUri!.AbsolutePath.TrimStart('/'));
            Requests.Add(key);
            Sent.Add(request);
            if (_routes.TryGetValue(key, out var respond))
                return Task.FromResult(respond());

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static (CustomerSessionState State, StubHandler Handler, FakeSessionHint Hint) CreateState(bool hasHint = true)
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var logger = Mock.Of<Microsoft.Extensions.Logging.ILogger<CustomerSessionState>>();
        var hint = new FakeSessionHint(hasHint);


        return (new CustomerSessionState(httpClient, JsonOptions, logger, hint, new FakeCrossTabLock()), handler, hint);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object payload) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), System.Text.Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage RawJson(HttpStatusCode status, string payload) => new(status)
    {
        Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Empty(HttpStatusCode status) => new(status) { Content = new StringContent(string.Empty) };


    private static HttpResponseMessage RateLimited(int retryAfterSeconds = 60) =>
        RawJson(HttpStatusCode.TooManyRequests,
            $$"""{"error":"Demasiados intentos. Intentá nuevamente en {{retryAfterSeconds}} segundos","retryAfter":{{retryAfterSeconds}}}""");

    private static void RouteAntiforgery(StubHandler handler) =>
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));

    private static void RouteHappyRefresh(StubHandler handler, string meEmail = "jane@test.com")
    {
        RouteAntiforgery(handler);
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
            Json(HttpStatusCode.OK, new CustomerRefreshResponse
            {
                AccessToken = "access-token",
                Customer = new CustomerDto { Id = Guid.NewGuid(), Email = meEmail, FullName = "Refresh Payload" }
            }));
    }



    [Fact]
    public async Task Bootstrap_NoSessionHint_SkipsExchange_AndStaysGuest()
    {
        var (state, handler, hint) = CreateState(hasHint: false);

        await state.InitializeAsync();


        Assert.Empty(handler.Requests);
        Assert.Equal(1, hint.Reads);
        Assert.Equal(CustomerSessionRestoreStatus.Guest, state.RestoreStatus);
        Assert.Null(state.RestoreError);
        Assert.False(state.IsAuthenticated);
        Assert.Null(state.Customer);
        Assert.Null(state.AccessToken);
    }

    [Fact]
    public async Task Bootstrap_NoSessionHint_RaisesChangeOnce_ForTheHeader()
    {
        var (state, _, _) = CreateState(hasHint: false);
        var changes = 0;
        state.OnChange += () => changes++;

        await state.InitializeAsync();

        Assert.Equal(1, changes);
    }



    [Fact]
    public async Task Bootstrap_RefreshRejectedWith401_ContinuesAsGuest()
    {
        var (state, handler, _) = CreateState();
        RouteAntiforgery(handler);
        handler.On(HttpMethod.Post, "api/account/refresh", () => Empty(HttpStatusCode.Unauthorized));

        await state.InitializeAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Guest, state.RestoreStatus);
        Assert.Null(state.RestoreError);
        Assert.False(state.IsAuthenticated);
        Assert.Null(state.Customer);
        Assert.Null(state.AccessToken);
    }

    [Fact]
    public async Task Bootstrap_Success_PromotesSession_WithMeProfileAsSourceOfTruth()
    {
        var (state, handler, _) = CreateState();
        RouteHappyRefresh(handler);
        handler.On(HttpMethod.Get, "api/account/me", () =>
            Json(HttpStatusCode.OK, new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane From Me", Phone = "+51 999" }));

        var changed = false;
        state.OnChange += () => changed = true;

        await state.InitializeAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Authenticated, state.RestoreStatus);
        Assert.True(state.IsAuthenticated);
        Assert.Equal("access-token", state.AccessToken);
        Assert.NotNull(state.Customer);
        Assert.Equal("Jane From Me", state.Customer!.FullName);
        Assert.True(changed);
    }

    [Fact]
    public async Task Bootstrap_MeFails_FallsBackToRefreshPayloadProfile()
    {
        var (state, handler, _) = CreateState();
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
        var (state, handler, _) = CreateState();
        var refreshCalls = 0;
        RouteHappyRefresh(handler);
        handler.On(HttpMethod.Post, "api/account/refresh", () => { refreshCalls++; return Empty(HttpStatusCode.Unauthorized); });

        await state.InitializeAsync();
        await state.InitializeAsync();

        Assert.Equal(1, refreshCalls);
        Assert.False(state.IsAuthenticated);
    }



    [Fact]
    public async Task Bootstrap_AntiforgeryRateLimited_ReportsRetryableFailure_WithServerRetryHint()
    {
        var (state, handler, _) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => RateLimited());

        await state.InitializeAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.Equal("Demasiados intentos. Intentá nuevamente en 60 segundos", state.RestoreError);
        Assert.False(state.IsAuthenticated);

        Assert.DoesNotContain(handler.Requests, r => r.Endpoint == "api/account/refresh");
    }

    [Fact]
    public async Task Bootstrap_AntiforgeryUnavailable_ReportsRetryableFailure_WithGenericRetryMessage()
    {
        var (state, handler, _) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => Empty(HttpStatusCode.InternalServerError));

        await state.InitializeAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.Equal(CustomerSessionState.DefaultRestoreErrorMessage, state.RestoreError);
    }

    [Fact]
    public async Task Bootstrap_EmptyAntiforgeryToken_ReportsRetryableFailure()
    {
        var (state, handler, _) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "", HeaderName = "" }));

        await state.InitializeAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.False(state.IsAuthenticated);
    }

    [Fact]
    public async Task Bootstrap_RefreshRateLimited_ReportsRetryableFailure()
    {
        var (state, handler, _) = CreateState();
        RouteAntiforgery(handler);
        handler.On(HttpMethod.Post, "api/account/refresh", () => RateLimited(45));

        await state.InitializeAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.Equal("Demasiados intentos. Intentá nuevamente en 45 segundos", state.RestoreError);
        Assert.False(state.IsAuthenticated);
    }

    [Fact]
    public async Task RetryRestoreAsync_AfterTransientFailure_RestoresTheSession()
    {
        var (state, handler, _) = CreateState();
        var limited = true;
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            limited ? RateLimited() : Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
            Json(HttpStatusCode.OK, new CustomerRefreshResponse
            {
                AccessToken = "access-token",
                Customer = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" }
            }));

        await state.InitializeAsync();
        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);

        limited = false;
        await state.RetryRestoreAsync();

        Assert.Equal(CustomerSessionRestoreStatus.Authenticated, state.RestoreStatus);
        Assert.Null(state.RestoreError);
        Assert.True(state.IsAuthenticated);
        Assert.Equal("access-token", state.AccessToken);
    }

    [Fact]
    public async Task RetryRestoreAsync_WhenGuest_DoesNothing()
    {
        var (state, handler, _) = CreateState(hasHint: false);
        await state.InitializeAsync();

        await state.RetryRestoreAsync();

        Assert.Empty(handler.Requests);
        Assert.Equal(CustomerSessionRestoreStatus.Guest, state.RestoreStatus);
    }



    [Fact]
    public async Task GetAntiforgeryTokenAsync_WhenBudgetExhausted_ThrowsCsrfUnavailable_WithRetryHint()
    {
        var (state, handler, _) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => RateLimited());

        var ex = await Assert.ThrowsAsync<CustomerCsrfUnavailableException>(
            () => state.GetAntiforgeryTokenAsync());

        Assert.Equal("Demasiados intentos. Intentá nuevamente en 60 segundos", ex.Message);

        Assert.IsAssignableFrom<CustomerApiException>(ex);
    }

    [Fact]
    public async Task GetAntiforgeryTokenAsync_WhenTokenEmpty_ThrowsCsrfUnavailable_WithGenericMessage()
    {
        var (state, handler, _) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "", HeaderName = "" }));

        var ex = await Assert.ThrowsAsync<CustomerCsrfUnavailableException>(
            () => state.GetAntiforgeryTokenAsync());

        Assert.Equal(CustomerHttpService.CsrfUnavailableMessage, ex.Message);
    }



    [Fact]
    public void ApplySignIn_PromotesSession_AndRaisesChange()
    {
        var (state, _, _) = CreateState(hasHint: false);
        var customer = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane Doe" };
        var changed = false;
        state.OnChange += () => changed = true;

        state.ApplySignIn("token", customer);

        Assert.True(state.IsAuthenticated);
        Assert.Equal("token", state.AccessToken);
        Assert.Equal(customer, state.Customer);
        Assert.Equal(CustomerSessionRestoreStatus.Authenticated, state.RestoreStatus);
        Assert.True(changed);
    }

    [Fact]
    public async Task SignOut_ReturnsToGuest_AndClearsTheRestoreError()
    {
        var (state, handler, _) = CreateState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => RateLimited());
        await state.InitializeAsync();
        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);

        state.SignOut();

        Assert.Equal(CustomerSessionRestoreStatus.Guest, state.RestoreStatus);
        Assert.Null(state.RestoreError);
        Assert.False(state.IsAuthenticated);
    }






    [Fact]
    public async Task LogoutAsync_PostsAccountLogout_WithBearerAndAntiforgery_ThenReturnsToGuest()
    {
        var (state, handler, _) = CreateState(hasHint: false);
        var customer = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane Doe" };
        state.ApplySignIn("access-token", customer);
        RouteAntiforgery(handler);
        handler.On(HttpMethod.Post, "api/account/logout", () => Empty(HttpStatusCode.OK));

        await state.LogoutAsync();

        var logout = Assert.Single(handler.Sent, r => r.RequestUri!.AbsolutePath == "/api/account/logout");
        Assert.Equal(HttpMethod.Post, logout.Method);
        Assert.Equal("Bearer", logout.Headers.Authorization?.Scheme);
        Assert.Equal("access-token", logout.Headers.Authorization?.Parameter);
        Assert.True(logout.Headers.TryGetValues(AccountHeaderNames.Antiforgery, out var csrf));
        Assert.Equal("csrf", Assert.Single(csrf));
        Assert.False(state.IsAuthenticated);
        Assert.Null(state.AccessToken);
        Assert.Null(state.Customer);
        Assert.Equal(CustomerSessionRestoreStatus.Guest, state.RestoreStatus);
    }

    [Fact]
    public async Task LogoutAsync_WhenServerRejects_StillReturnsToGuest()
    {
        var (state, handler, _) = CreateState(hasHint: false);
        state.ApplySignIn("access-token", new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" });
        RouteAntiforgery(handler);
        handler.On(HttpMethod.Post, "api/account/logout", () => Empty(HttpStatusCode.InternalServerError));

        await state.LogoutAsync();

        Assert.Contains(handler.Requests, r => r == (HttpMethod.Post, "api/account/logout"));
        Assert.False(state.IsAuthenticated);
        Assert.Null(state.AccessToken);
    }

    [Fact]
    public async Task LogoutAsync_WhenGuest_DoesNotCallTheApi()
    {
        var (state, handler, _) = CreateState(hasHint: false);

        await state.LogoutAsync();

        Assert.Empty(handler.Requests);
        Assert.False(state.IsAuthenticated);
    }
}
