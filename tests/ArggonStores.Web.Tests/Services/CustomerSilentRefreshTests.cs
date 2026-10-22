using System.Net;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Mid-session silent refresh for the customer session (mirrors the staff
/// spec-session-persistence-100 contract): a 401 on an authenticated customer call
/// triggers exactly one single-flight refresh and retries the original request once;
/// a genuine refresh rejection (401: expired/revoked family) signs the session out to
/// the guest UX; a CSRF-shaped failure (stale/unavailable antiforgery pair) is retried
/// once with a fresh token, and a persistent environment failure (CSRF, rate limit,
/// server error) keeps the session with a recoverable notice instead of a silent
/// sign-out (task-mid-session-refresh-csrf-signout); guest 401s are never intercepted.
/// </summary>
public class CustomerSilentRefreshTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class StubHandler : HttpMessageHandler
    {
        public int AddressCalls;
        public int RefreshPosts;
        public int AntiforgeryGets;
        private readonly Dictionary<(HttpMethod Method, string Endpoint), Func<HttpResponseMessage>> _routes = new();

        public void On(HttpMethod method, string endpoint, Func<HttpResponseMessage> respond) => _routes[(method, endpoint)] = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var endpoint = request.RequestUri!.AbsolutePath.TrimStart('/');
            var key = (request.Method, endpoint);
            if (endpoint == "api/account/addresses") AddressCalls++;
            if (endpoint == "api/account/refresh" && request.Method == HttpMethod.Post) RefreshPosts++;
            if (endpoint == "api/account/antiforgery/token") AntiforgeryGets++;
            if (_routes.TryGetValue(key, out var respond))
                return Task.FromResult(respond());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static (AddressService Service, StubHandler Handler, FakeCustomerSession Session) CreateAddressService(string? initialToken)
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var session = new FakeCustomerSession(initialToken);
        var service = new AddressService(httpClient, session, JsonOptions, Mock.Of<Microsoft.Extensions.Logging.ILogger<AddressService>>());
        return (service, handler, session);
    }

    private static (CustomerSessionState State, StubHandler Handler) CreateSessionState()
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var logger = Mock.Of<Microsoft.Extensions.Logging.ILogger<CustomerSessionState>>();
        // These tests exercise the mid-session refresh path (ApplySignIn), not the
        // bootstrap, so the hint is present but irrelevant. Inline cross-tab lock (no
        // mutual exclusion): single-tab tests keep the pre-mutex semantics.
        return (new CustomerSessionState(httpClient, JsonOptions, logger, new FakeSessionHint(hasHint: true), new FakeCrossTabLock()), handler);
    }

    /// <summary>
    /// Pipeline-level fixture: the REAL <see cref="CustomerSessionState"/> behind an
    /// <see cref="AddressService"/>, so the shared pipeline's session-expired hook and
    /// its recoverable-failure coupling are exercised end to end.
    /// </summary>
    private static (AddressService Service, StubHandler Handler, CustomerSessionState State) CreateAddressServiceWithRealState()
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var state = new CustomerSessionState(
            httpClient, JsonOptions, Mock.Of<Microsoft.Extensions.Logging.ILogger<CustomerSessionState>>(), new FakeSessionHint(hasHint: true), new FakeCrossTabLock());
        var service = new AddressService(httpClient, state, JsonOptions, Mock.Of<Microsoft.Extensions.Logging.ILogger<AddressService>>());
        return (service, handler, state);
    }

    private static CustomerDto AnyCustomer() => new() { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" };

    private static HttpResponseMessage Json(HttpStatusCode status, object payload) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), System.Text.Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Empty(HttpStatusCode status) => new(status) { Content = new StringContent(string.Empty) };

    private static void RouteHappyRefresh(StubHandler handler, string token = "renewed-token", int delayMs = 0) =>
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
        {
            if (delayMs > 0)
                Task.Delay(delayMs).GetAwaiter().GetResult(); // widen the refresh window for the single-flight test
            return Json(HttpStatusCode.OK, new CustomerRefreshResponse
            {
                AccessToken = token,
                Customer = new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane Refreshed" }
            });
        });

    [Fact]
    public async Task Authenticated401_RefreshesOnce_RetriesOriginalRequest_WithNewToken()
    {
        var (service, handler, session) = CreateAddressService("stale-token");
        // First attempt: 401 (stale bearer). Retry: 200 → AddressService returns [].
        handler.On(HttpMethod.Get, "api/account/addresses", () =>
            handler.AddressCalls == 1 ? Empty(HttpStatusCode.Unauthorized) : Empty(HttpStatusCode.OK));

        var addresses = await service.GetAddressesAsync();

        Assert.NotNull(addresses);
        Assert.Equal(2, handler.AddressCalls); // original + exactly one retry
        Assert.Equal(1, session.RefreshCalls);
        Assert.Equal("fresh-token", session.AccessToken);
        Assert.False(session.SignedOut);
    }

    [Fact]
    public async Task RefreshFailure_SignsOut_ToGuestExperience()
    {
        var (service, handler, session) = CreateAddressService("stale-token");
        session.RefreshSucceeds = false;
        handler.On(HttpMethod.Get, "api/account/addresses", () => Empty(HttpStatusCode.Unauthorized));

        var addresses = await service.GetAddressesAsync(); // non-success → [] per AddressService contract

        Assert.Empty(addresses);
        Assert.Equal(1, session.RefreshCalls);
        Assert.Equal(1, handler.AddressCalls); // no retry after a failed refresh
        Assert.True(session.SignedOut);
        Assert.Null(session.AccessToken);
        Assert.False(session.IsAuthenticated);
    }

    [Fact]
    public async Task RetryStill401_AfterSuccessfulRefresh_SignsOut_WithOnlyOneRefresh()
    {
        var (service, handler, session) = CreateAddressService("stale-token");
        handler.On(HttpMethod.Get, "api/account/addresses", () => Empty(HttpStatusCode.Unauthorized));

        var addresses = await service.GetAddressesAsync();

        Assert.Empty(addresses);
        Assert.Equal(2, handler.AddressCalls); // original + one retry
        Assert.Equal(1, session.RefreshCalls); // never a second refresh
        Assert.True(session.SignedOut);
    }

    [Fact]
    public async Task Guest401_IsNotIntercepted()
    {
        var (service, handler, session) = CreateAddressService(initialToken: null);
        handler.On(HttpMethod.Get, "api/account/addresses", () => Empty(HttpStatusCode.Unauthorized));

        var addresses = await service.GetAddressesAsync();

        Assert.Empty(addresses);
        Assert.Equal(1, handler.AddressCalls);
        Assert.Equal(0, session.RefreshCalls);
        Assert.False(session.SignedOut);
    }

    [Fact]
    public async Task ConcurrentRefreshes_AreSingleFlight_OnlyOneHttpRefresh()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        RouteHappyRefresh(handler, delayMs: 100); // all callers observe the same stale token while the first refresh is in flight

        state.ApplySignIn("stale-token", new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" });

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => state.TrySilentRefreshAsync(CancellationToken.None))));

        Assert.All(results, r => Assert.True(r));
        Assert.Equal(1, handler.RefreshPosts); // single-flight: one HTTP refresh total
        Assert.Equal("renewed-token", state.AccessToken);
        Assert.True(state.IsAuthenticated);
    }

    [Fact]
    public async Task CustomerSessionState_RefreshFailure_SignsOut_AndRaisesChange()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () => Empty(HttpStatusCode.Unauthorized));

        state.ApplySignIn("stale-token", new CustomerDto { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" });
        var changed = false;
        state.OnChange += () => changed = true;

        var refreshed = await state.TrySilentRefreshAsync(CancellationToken.None);

        Assert.False(refreshed);
        Assert.False(state.IsAuthenticated);
        Assert.Null(state.AccessToken);
        Assert.Null(state.Customer);
        Assert.True(changed);
    }

    // ── CSRF-shaped mid-session refresh failures recover instead of signing out
    //    (task-mid-session-refresh-csrf-signout) ──

    [Fact]
    public async Task MidSessionRefresh_CsrfFetchFailsOnce_RefetchesAndRecovers_WithoutSignOut()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            handler.AntiforgeryGets == 1
                ? Empty(HttpStatusCode.InternalServerError) // one-off hiccup
                : Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        RouteHappyRefresh(handler);

        state.ApplySignIn("stale-token", AnyCustomer());

        var refreshed = await state.TrySilentRefreshAsync(CancellationToken.None);

        Assert.True(refreshed);
        Assert.Equal(2, handler.AntiforgeryGets); // exactly one fresh-token refetch
        Assert.Equal(1, handler.RefreshPosts);
        Assert.Equal("renewed-token", state.AccessToken);
        Assert.True(state.IsAuthenticated);
        Assert.Equal(CustomerSessionRestoreStatus.Authenticated, state.RestoreStatus);
        Assert.False(state.IsRefreshFailureRecoverable);
    }

    [Fact]
    public async Task MidSessionRefresh_StaleCsrfPair400_RetriesOnceWithFreshToken_AndRecovers()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        // First exchange: the antiforgery pair went stale mid-session (the filter's 400).
        // Retry with a freshly fetched token: 200.
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
            handler.RefreshPosts == 1
                ? Json(HttpStatusCode.BadRequest, new { error = "Missing or invalid antiforgery token." })
                : Json(HttpStatusCode.OK, new CustomerRefreshResponse { AccessToken = "renewed-token", Customer = AnyCustomer() }));

        state.ApplySignIn("stale-token", AnyCustomer());

        var refreshed = await state.TrySilentRefreshAsync(CancellationToken.None);

        Assert.True(refreshed);
        Assert.Equal(2, handler.RefreshPosts); // exactly one bounded retry — never a loop
        Assert.Equal("renewed-token", state.AccessToken);
        Assert.True(state.IsAuthenticated);
        Assert.Null(state.RestoreError);
        Assert.False(state.IsRefreshFailureRecoverable);
    }

    [Fact]
    public async Task MidSessionRefresh_PersistentCsrfUnavailability_KeepsSession_AsRecoverable_NotGuest()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => Empty(HttpStatusCode.InternalServerError));

        state.ApplySignIn("stale-token", AnyCustomer());
        var changed = false;
        state.OnChange += () => changed = true;

        var refreshed = await state.TrySilentRefreshAsync(CancellationToken.None);

        Assert.False(refreshed);
        // The session is NOT torn down: the refresh cookie may still be perfectly valid.
        Assert.True(state.IsAuthenticated);
        Assert.Equal("stale-token", state.AccessToken);
        Assert.NotNull(state.Customer);
        Assert.True(changed); // the recoverable notice is raised, not a sign-out
        Assert.True(state.IsRefreshFailureRecoverable);
        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.Equal(CustomerSessionState.DefaultRestoreErrorMessage, state.RestoreError);
        Assert.Equal(2, handler.AntiforgeryGets); // bounded: one refetch, then stop
        Assert.Equal(0, handler.RefreshPosts); // the exchange is never sent without a token
    }

    [Fact]
    public async Task MidSessionRefresh_PersistentCsrf400_KeepsSession_AsRecoverable_Bounded()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
            Json(HttpStatusCode.BadRequest, new { error = "Missing or invalid antiforgery token." }));

        state.ApplySignIn("stale-token", AnyCustomer());

        var refreshed = await state.TrySilentRefreshAsync(CancellationToken.None);

        Assert.False(refreshed);
        Assert.True(state.IsAuthenticated); // recoverable path, not logout
        Assert.Equal("stale-token", state.AccessToken);
        Assert.True(state.IsRefreshFailureRecoverable);
        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.Equal("Missing or invalid antiforgery token.", state.RestoreError);
        Assert.Equal(2, handler.RefreshPosts); // first attempt + exactly one retry
        Assert.Equal(2, handler.AntiforgeryGets);
    }

    [Fact]
    public async Task MidSessionRefresh_RefreshRateLimited_KeepsSession_AsRecoverable_WithoutImmediateRetry()
    {
        var (state, handler) = CreateSessionState();
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () =>
            Json(HttpStatusCode.TooManyRequests, new { error = "Demasiados intentos. Intentá nuevamente en 45 segundos", retryAfter = 45 }));

        state.ApplySignIn("stale-token", AnyCustomer());

        var refreshed = await state.TrySilentRefreshAsync(CancellationToken.None);

        Assert.False(refreshed);
        Assert.True(state.IsAuthenticated); // not a session kill
        Assert.True(state.IsRefreshFailureRecoverable);
        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
        Assert.Equal("Demasiados intentos. Intentá nuevamente en 45 segundos", state.RestoreError);
        Assert.Equal(1, handler.RefreshPosts); // 429 is not CSRF-shaped: no immediate retry
    }

    // ── the shared pipeline respects the recoverable classification ──

    [Fact]
    public async Task Pipeline_RecoverableRefreshFailure_KeepsTheSessionIntact()
    {
        var (service, handler, state) = CreateAddressServiceWithRealState();
        state.ApplySignIn("stale-token", AnyCustomer());
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () => Empty(HttpStatusCode.InternalServerError));
        handler.On(HttpMethod.Get, "api/account/addresses", () => Empty(HttpStatusCode.Unauthorized));

        var addresses = await service.GetAddressesAsync();

        Assert.Empty(addresses); // the 401 still surfaces its normal error path
        Assert.Equal(1, handler.AddressCalls); // no retry after a failed refresh
        Assert.True(state.IsAuthenticated); // the pipeline did NOT sign the customer out
        Assert.Equal("stale-token", state.AccessToken);
        Assert.True(state.IsRefreshFailureRecoverable);
        Assert.Equal(CustomerSessionRestoreStatus.Failed, state.RestoreStatus);
    }

    [Fact]
    public async Task Pipeline_GenuineRefreshRejection_StillSignsOut()
    {
        var (service, handler, state) = CreateAddressServiceWithRealState();
        state.ApplySignIn("stale-token", AnyCustomer());
        handler.On(HttpMethod.Get, "api/account/antiforgery/token", () =>
            Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));
        handler.On(HttpMethod.Post, "api/account/refresh", () => Empty(HttpStatusCode.Unauthorized));
        handler.On(HttpMethod.Get, "api/account/addresses", () => Empty(HttpStatusCode.Unauthorized));

        var addresses = await service.GetAddressesAsync();

        Assert.Empty(addresses);
        Assert.False(state.IsAuthenticated); // genuine rejection still ends the session
        Assert.Null(state.AccessToken);
        Assert.Equal(CustomerSessionRestoreStatus.Guest, state.RestoreStatus);
        Assert.False(state.IsRefreshFailureRecoverable);
    }
}
