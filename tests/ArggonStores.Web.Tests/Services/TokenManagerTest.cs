using System.Net;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Services;

public class TokenManagerTest
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip
    };

    private static TokenManager CreateManager(GatedHttpMessageHandler handler, TestAuthState authState, out IServiceProvider provider)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAuthState>(authState);
        provider = services.BuildServiceProvider();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        return new TokenManager(httpClient, provider, JsonOptions);
    }

    private static HttpResponseMessage RefreshSuccessJson(string accessToken, string refreshToken) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new
                {
                    accessToken,
                    refreshToken,
                    user = new { id = Guid.NewGuid().ToString(), storeId = (string?)null, username = "test", fullName = "Test User", role = "Admin" }
                }),
                System.Text.Encoding.UTF8,
                "application/json")
        };

    [Fact]
    public async Task RefreshAsync_ConcurrentCalls_IssuesExactlyOneHttpCall_BothSucceed()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("new-access", "new-refresh"), gateFirstRequest: true);
        var authState = new TestAuthState { AccessToken = "expired-access", RefreshToken = "old-refresh" };
        var manager = CreateManager(handler, authState, out _);

        var caller1 = manager.RefreshAsync();
        await handler.WaitForRequestEnteredAsync();
        var caller2 = manager.RefreshAsync();

        // Let the single in-flight HTTP refresh complete and rotate tokens;
        // caller2 should then skip the HTTP call via post-lock re-validation.
        handler.ReleaseRequest();
        var results = await Task.WhenAll(caller1, caller2);

        Assert.True(results[0]);
        Assert.True(results[1]);
        Assert.Single(handler.Requests);
        Assert.Equal("/api/auth/refresh", handler.Requests[0].RequestUri?.PathAndQuery);
        Assert.Equal("new-access", authState.AccessToken);
        Assert.Equal("new-refresh", authState.RefreshToken);
    }

    [Fact]
    public async Task RefreshAsync_CallerWaitingWhileTokensRotated_SkipsAdditionalHttpCall()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("new-access", "new-refresh"), gateFirstRequest: true);
        var authState = new TestAuthState { AccessToken = "expired-access", RefreshToken = "old-refresh" };
        var manager = CreateManager(handler, authState, out _);

        var caller1 = manager.RefreshAsync();
        await handler.WaitForRequestEnteredAsync();
        var caller2 = manager.RefreshAsync();

        handler.ReleaseRequest();
        var results = await Task.WhenAll(caller1, caller2);

        // Only caller1 hit the wire; caller2 observed the rotated token and skipped.
        Assert.Equal(1, handler.Requests.Count(r => r.RequestUri?.PathAndQuery == "/api/auth/refresh"));
        Assert.All(results, r => Assert.True(r));
    }

    [Fact]
    public async Task RefreshAsync_LogoutDuringInFlightRefresh_WaitsThenSessionStaysLoggedOut()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("new-access", "new-refresh"), gateFirstRequest: true);
        var authState = new TestAuthState { AccessToken = "expired-access", RefreshToken = "old-refresh" };
        var manager = CreateManager(handler, authState, out _);

        var refresh = manager.RefreshAsync();
        await handler.WaitForRequestEnteredAsync();

        // Logout (local or remote) blocks behind the refresh lock: the
        // in-flight refresh can never apply tokens after the invalidation.
        var invalidate = manager.InvalidateSessionAsync();
        Assert.False(invalidate.IsCompleted);

        handler.ReleaseRequest();
        var refreshed = await refresh;
        await invalidate;
        authState.Logout();

        Assert.True(refreshed);
        Assert.Null(authState.AccessToken);
        Assert.Null(authState.RefreshToken);
    }

    [Fact]
    public async Task InvalidateSessionAsync_WaitsForInFlightRefreshToFinishApplying()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("new-access", "new-refresh"), gateFirstRequest: true);
        var authState = new TestAuthState { AccessToken = "expired-access", RefreshToken = "old-refresh" };
        var manager = CreateManager(handler, authState, out _);

        var refresh = manager.RefreshAsync();
        await handler.WaitForRequestEnteredAsync();

        // Invalidation must block behind the refresh lock instead of racing it.
        var invalidate = manager.InvalidateSessionAsync();
        Assert.False(invalidate.IsCompleted);

        handler.ReleaseRequest();
        await Task.WhenAll(refresh, invalidate);
        var refreshed = await refresh;

        // The refresh applied its result before the generation bump, so a
        // subsequent logout clears the session with no resurrection window.
        Assert.True(refreshed);
        Assert.Equal("new-access", authState.AccessToken);
    }

    [Fact]
    public async Task RefreshAsync_NoRefreshToken_ReturnsFalseWithoutHttpCall()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("new-access", "new-refresh"));
        var authState = new TestAuthState();
        var manager = CreateManager(handler, authState, out _);

        var refreshed = await manager.RefreshAsync();

        Assert.False(refreshed);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RefreshAsync_RefreshEndpointReturns401_ReturnsFalse()
    {
        var handler = new GatedHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"invalid token\"}")
        });
        var authState = new TestAuthState { AccessToken = "expired-access", RefreshToken = "invalid-refresh" };
        var manager = CreateManager(handler, authState, out _);

        var refreshed = await manager.RefreshAsync();

        Assert.False(refreshed);
        Assert.Single(handler.Requests);
        Assert.Equal("expired-access", authState.AccessToken);
        Assert.Equal("invalid-refresh", authState.RefreshToken);
    }

    [Fact]
    public void UpdateTokens_SetsTokenPairAtomically()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("a", "b"));
        var authState = new TestAuthState();
        var manager = CreateManager(handler, authState, out _);

        manager.UpdateTokens("access-1", "refresh-1");

        Assert.Equal("access-1", authState.AccessToken);
        Assert.Equal("refresh-1", authState.RefreshToken);
    }

    [Fact]
    public async Task RefreshAsync_Success_PersistsRefreshTokenAndSchedulesRefresh()
    {
        var handler = new GatedHttpMessageHandler(RefreshSuccessJson("new-access", "new-refresh"));
        var authState = new TestAuthState { AccessToken = "expired-access", RefreshToken = "old-refresh" };
        var manager = CreateManager(handler, authState, out _);

        var refreshed = await manager.RefreshAsync();

        Assert.True(refreshed);
        Assert.Equal("new-refresh", authState.PersistedRefreshToken);
        Assert.Equal(TimeSpan.FromMinutes(30), authState.ScheduledRefreshDelay);
    }

    /// <summary>
    /// Handler that records requests and gates the first response behind a
    /// signal so tests can inject logout/rotation while a refresh is in flight.
    /// </summary>
    private sealed class GatedHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        private readonly bool _gateFirstRequest;
        private readonly TaskCompletionSource _requestEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _requestsSeen;

        public List<HttpRequestMessage> Requests { get; } = new();

        public GatedHttpMessageHandler(HttpResponseMessage response, bool gateFirstRequest = false)
        {
            _response = response;
            _gateFirstRequest = gateFirstRequest;
        }

        public Task WaitForRequestEnteredAsync() => _requestEntered.Task;

        public void ReleaseRequest() => _release.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (_gateFirstRequest && Interlocked.Increment(ref _requestsSeen) == 1)
            {
                _requestEntered.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return _response;
        }
    }

    private sealed class TestAuthState : IAuthState, IAuthStateTokenMutator
    {
        public UserDto? User { get; set; }
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public string? StoreId { get; set; }
        public bool IsAuthenticated => !string.IsNullOrEmpty(AccessToken);
        public bool IsManager => User?.Role == "Manager";

        void IAuthStateTokenMutator.SetTokens(string? accessToken, string? refreshToken)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
        }

        public string? PersistedRefreshToken { get; private set; }
        public TimeSpan ScheduledRefreshDelay { get; private set; }

        public event Action? OnChange;
        public event Action? OnRefreshNeeded;

        public Task InitializeAsync() => Task.CompletedTask;
        public Task LoginWithResponseAsync(LoginResponse response) => Task.CompletedTask;
        public Task Logout()
        {
            AccessToken = null;
            RefreshToken = null;
            return Task.CompletedTask;
        }
        public void ScheduleRefresh(TimeSpan delay) => ScheduledRefreshDelay = delay;
        public void CancelRefresh() { }
        public Task PersistRefreshTokenAsync(string refreshToken)
        {
            PersistedRefreshToken = refreshToken;
            return Task.CompletedTask;
        }
        public TimeSpan GetRefreshDelay() => TimeSpan.FromMinutes(30);
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
