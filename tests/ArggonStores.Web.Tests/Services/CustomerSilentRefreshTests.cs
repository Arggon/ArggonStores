using System.Net;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Mid-session silent refresh for the customer session (mirrors the staff
/// spec-session-persistence-100 contract): a 401 on an authenticated customer call
/// triggers exactly one single-flight refresh and retries the original request once;
/// a failed refresh (or a 401 on the retry) signs the session out to the guest UX;
/// guest 401s are never intercepted.
/// </summary>
public class CustomerSilentRefreshTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Stand-in <see cref="ICustomerSessionState"/> whose token flips when the silent refresh runs.</summary>
    private sealed class FakeSession : ICustomerSessionState
    {
        public bool IsAuthenticated { get; private set; }
        public CustomerDto? Customer { get; private set; } = new() { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" };
        public string? AccessToken { get; set; }
        public int RefreshCalls { get; private set; }
        public bool SignedOut { get; private set; }
        public bool RefreshSucceeds { get; set; } = true;
#pragma warning disable CS0067
        public event Action? OnChange;
#pragma warning restore CS0067

        public FakeSession(string? initialToken) { AccessToken = initialToken; IsAuthenticated = initialToken is not null; }

        public Task InitializeAsync() => Task.CompletedTask;
        public Task<string?> GetAntiforgeryTokenAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public void ApplySignIn(string accessToken, CustomerDto customer) { AccessToken = accessToken; Customer = customer; IsAuthenticated = true; }
        public void UpdateCustomer(CustomerDto customer) { Customer = customer; }

        public Task<bool> TrySilentRefreshAsync(CancellationToken ct = default)
        {
            RefreshCalls++;
            if (!RefreshSucceeds) { SignOut(); return Task.FromResult(false); }
            AccessToken = "fresh-token";
            return Task.FromResult(true);
        }

        public void SignOut() { AccessToken = null; Customer = null; IsAuthenticated = false; SignedOut = true; }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public int AddressCalls;
        public int RefreshPosts;
        private readonly Dictionary<(HttpMethod Method, string Endpoint), Func<HttpResponseMessage>> _routes = new();

        public void On(HttpMethod method, string endpoint, Func<HttpResponseMessage> respond) => _routes[(method, endpoint)] = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var endpoint = request.RequestUri!.AbsolutePath.TrimStart('/');
            var key = (request.Method, endpoint);
            if (endpoint == "api/account/addresses") AddressCalls++;
            if (endpoint == "api/account/refresh" && request.Method == HttpMethod.Post) RefreshPosts++;
            if (_routes.TryGetValue(key, out var respond))
                return Task.FromResult(respond());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static (AddressService Service, StubHandler Handler, FakeSession Session) CreateAddressService(string? initialToken)
    {
        var handler = new StubHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var session = new FakeSession(initialToken);
        var service = new AddressService(httpClient, session, JsonOptions, Mock.Of<Microsoft.Extensions.Logging.ILogger<AddressService>>());
        return (service, handler, session);
    }

    private static (CustomerSessionState State, StubHandler Handler) CreateSessionState()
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
}
