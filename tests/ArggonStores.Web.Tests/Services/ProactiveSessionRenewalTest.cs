using System.Net;
using System.Text;
using System.Text.Json;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Moq;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-proactive-session-renewal-dead-code, end to end at the unit boundary: a real
/// <see cref="AuthState"/> timer / cross-tab relay feeds the
/// <see cref="ProactiveTokenRefresher"/> bridge, which renews through the real
/// single-flight <see cref="TokenManager"/> — a <c>POST /api/auth/refresh</c> happens
/// with no 401 anywhere in the flow (renewal before expiry, not 401 repair).
/// </summary>
public class ProactiveSessionRenewalTest : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip
    };

    private const string RefreshResponseJson = """
        {
          "accessToken": "new-access",
          "refreshToken": "new-refresh",
          "user": {
            "id": "00000000-0000-0000-0000-000000000001",
            "storeId": null,
            "username": "admin",
            "fullName": "Admin User",
            "role": "Manager"
          }
        }
        """;

    private readonly FakeLocalStorageModule _localStorage = new();
    private readonly RecordingRefreshHandler _refreshHandler = new();
    private readonly Mock<IBroadcastChannelService> _broadcastChannel = new();
    private readonly ServiceProvider _provider;
    private readonly AuthState _authState;
    private readonly ITokenManager _tokenManager;
    private readonly ProactiveTokenRefresher _refresher;

    public ProactiveSessionRenewalTest()
    {
        _broadcastChannel.Setup(c => c.PostMessageAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_localStorage.Object);
        var storage = new LocalStorage(jsRuntime.Object);

        var services = new ServiceCollection();
        services.AddSingleton<ITokenManager>(sp => new TokenManager(
            new HttpClient(_refreshHandler) { BaseAddress = new Uri("http://localhost/") },
            sp,
            JsonOptions));
        services.AddSingleton<IAuthState>(sp => new AuthState(
            storage,
            new HttpClient { BaseAddress = new Uri("http://localhost/") },
            sp.GetRequiredService<ITokenManager>(),
            _broadcastChannel.Object,
            Mock.Of<IQueryCacheService>(),
            NullLogger<AuthState>.Instance));
        _provider = services.BuildServiceProvider();

        _authState = (AuthState)_provider.GetRequiredService<IAuthState>();
        _tokenManager = _provider.GetRequiredService<ITokenManager>();
        _refresher = new ProactiveTokenRefresher(_authState, _tokenManager, NullLogger<ProactiveTokenRefresher>.Instance);
    }

    [Fact]
    public async Task TimerFire_RefreshesSessionWithoutAny401()
    {
        // Authenticated tab, 75% through the access token's lifetime (delay 0 in the
        // test). The in-memory copy is stale because another tab rotated the
        // persisted head — the renewal must POST the persisted head.
        ((IAuthStateTokenMutator)_authState).SetTokens("access-1", "stale-head");
        SeedPersistedRefreshToken("head-1");

        _authState.ScheduleRefresh(TimeSpan.Zero);

        await WaitUntil.WaitUntilAsync(() => _authState.AccessToken == "new-access", description: "timer-driven proactive refresh");

        var request = Assert.Single(_refreshHandler.Requests);
        Assert.Equal("/api/auth/refresh", request.RequestUri?.PathAndQuery);
        Assert.Contains("head-1", _refreshHandler.RequestBodies[0]);
        Assert.Equal("new-access", _authState.AccessToken);
        Assert.Equal("new-refresh", _authState.RefreshToken);
        // The rotated head is persisted before it is exposed (storage is the source of truth).
        Assert.Equal("new-refresh", _localStorage.Storage[AuthState.RefreshTokenStorageKey]);
    }

    [Fact]
    public async Task CrossTabLoginSignal_RenewsSessionFromThePersistedHead()
    {
        await _authState.InitializeAsync();
        Assert.False(_authState.IsAuthenticated);

        // Tab A logs in: its refresh head lands in storage and the logged-in signal
        // is broadcast. Access tokens are never broadcast, so this tab still needs
        // its own — obtained from the persisted head.
        SeedPersistedRefreshToken("tab-a-head");
        _broadcastChannel.Raise(b => b.OnMessage += null, "logged-in");

        await WaitUntil.WaitUntilAsync(() => _authState.AccessToken == "new-access", description: "cross-tab login renewal");

        var request = Assert.Single(_refreshHandler.Requests);
        Assert.Equal("/api/auth/refresh", request.RequestUri?.PathAndQuery);
        Assert.Contains("tab-a-head", _refreshHandler.RequestBodies[0]);
        Assert.Equal("new-access", _authState.AccessToken);
        Assert.Equal("new-refresh", _localStorage.Storage[AuthState.RefreshTokenStorageKey]);
    }

    [Fact]
    public async Task CrossTabLoginSignal_WithoutPersistedHead_DoesNotRenew()
    {
        await _authState.InitializeAsync();
        var signals = 0;
        _authState.OnRefreshNeeded += () => signals++;

        _broadcastChannel.Raise(b => b.OnMessage += null, "logged-in");

        // No persisted head (e.g. the signing-in tab never got here or storage was
        // cleared): the signal is dropped instead of dialing with a memory-only token.
        Assert.Equal(0, signals);
        Assert.Empty(_refreshHandler.Requests);
    }

    [Fact]
    public async Task CrossTabLoginSignal_WhileAuthenticated_KeepsPerTabAccessToken()
    {
        await _authState.InitializeAsync();
        ((IAuthStateTokenMutator)_authState).SetTokens("own-access", "own-refresh");
        var signals = 0;
        _authState.OnRefreshNeeded += () => signals++;

        _broadcastChannel.Raise(b => b.OnMessage += null, "logged-in");

        // An already-authenticated tab keeps its own access token: the signal only
        // picks up tabs that hold no access token yet.
        Assert.Equal(0, signals);
        Assert.Empty(_refreshHandler.Requests);
        Assert.Equal("own-access", _authState.AccessToken);
    }

    [Fact]
    public async Task BootRestore_ConcurrentCrossTabLogin_PostsThePersistedHeadOnce()
    {
        // A persisted head exists at boot; the boot restore's renewal POST is held
        // in flight while another tab broadcasts "logged-in". The relay's refresh
        // must queue on the token manager's single-flight lock and adopt the boot
        // rotation via post-lock re-validation — NOT replay the same unrotated head
        // (a concurrent replay trips server-side reuse detection and revokes the
        // whole token family).
        SeedPersistedRefreshToken("boot-head");
        _refreshHandler.GateFirstRequest();

        var boot = _authState.InitializeAsync();
        await _refreshHandler.WaitForRequestEnteredAsync();

        // The broadcast handler runs synchronously up to the refresh lock: by the
        // time Raise returns, the relay has queued behind the boot restore holding
        // the pre-rotation persisted head.
        _broadcastChannel.Raise(b => b.OnMessage += null, "logged-in");
        _refreshHandler.ReleaseRequest();

        await boot;
        await WaitUntil.WaitUntilAsync(() => _authState.IsAuthenticated, description: "boot restore completes authenticated");

        // Exactly ONE POST happened: the relay adopted the rotation instead of
        // replaying the persisted head the boot restore was already presenting.
        var request = Assert.Single(_refreshHandler.Requests);
        Assert.Equal("/api/auth/refresh", request.RequestUri?.PathAndQuery);
        Assert.Contains("boot-head", _refreshHandler.RequestBodies[0]);
        Assert.Equal("new-access", _authState.AccessToken);
        Assert.Equal("new-refresh", _authState.RefreshToken);
        Assert.Equal("new-refresh", _localStorage.Storage[AuthState.RefreshTokenStorageKey]);
        Assert.Equal("admin", _authState.User?.Username);
    }

    public void Dispose()
    {
        _refresher.Dispose();
        _provider.Dispose();
    }

    private void SeedPersistedRefreshToken(string token)
    {
        // Mirrors another tab writing pos_refresh_token through localStorage.
        _ = _localStorage.HandleSetItem(new object?[] { AuthState.RefreshTokenStorageKey, token });
    }

    /// <summary>
    /// Refresh endpoint fake: records the refresh POSTs (and their bodies) and answers
    /// 200 with a fresh token pair. The first response can be gated behind a signal
    /// (GatedHttpMessageHandler pattern) so tests can interleave a cross-tab signal
    /// while a POST is in flight. Only the raw TokenManager HttpClient is wired to it.
    /// </summary>
    private sealed class RecordingRefreshHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource _requestEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _gateArmed;
        private int _requestsSeen;

        public List<HttpRequestMessage> Requests { get; } = new();
        public List<string?> RequestBodies { get; } = new();

        /// <summary>Holds the FIRST refresh response until <see cref="ReleaseRequest"/>.</summary>
        public void GateFirstRequest() => _gateArmed = true;

        public Task WaitForRequestEnteredAsync() => _requestEntered.Task;

        public void ReleaseRequest() => _release.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            if (_gateArmed && Interlocked.Increment(ref _requestsSeen) == 1)
            {
                _requestEntered.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(RefreshResponseJson, Encoding.UTF8, "application/json")
            };
        }
    }
}
