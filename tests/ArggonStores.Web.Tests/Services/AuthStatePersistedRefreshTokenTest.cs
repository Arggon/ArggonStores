using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-pos-multitab-token-cascade: the refresh token persisted under
/// <c>pos_refresh_token</c> is the cross-tab single source of truth. These tests
/// pin the <see cref="AuthState"/> half of that contract — reading the persisted
/// head (with the in-memory fallback only when storage is unavailable) and the
/// logout paths delegating the server revoke to the token manager's lock-held
/// current-head resolution (bug-logout-revokes-a-stale-persisted-refresh-head):
/// <c>/api/auth/logout</c> is row-scoped, so the head handed to it must be
/// resolved under the refresh single-flight lock, not from a possibly stale
/// snapshot here.
/// </summary>
public class AuthStatePersistedRefreshTokenTest
{
    private readonly FakeLocalStorageModule _localStorage = new();
    private readonly LocalStorage _storage;
    private readonly RecordingHttpMessageHandler _httpHandler = new();
    private readonly Mock<ITokenManager> _tokenManager = new();
    private readonly Mock<IBroadcastChannelService> _broadcastChannel = new();
    private readonly AuthState _authState;

    public AuthStatePersistedRefreshTokenTest()
    {
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_localStorage.Object);
        _storage = new LocalStorage(jsRuntime.Object);

        _tokenManager.Setup(m => m.InvalidateSessionAsync()).Returns(Task.CompletedTask);
        _tokenManager.Setup(m => m.RevokeCurrentHeadAsync()).Returns(Task.CompletedTask);
        _tokenManager
            .Setup(m => m.UpdateTokens(It.IsAny<string?>(), It.IsAny<string?>()))
            .Callback((string? accessToken, string? refreshToken) =>
                ((IAuthStateTokenMutator)_authState).SetTokens(accessToken, refreshToken));
        _broadcastChannel.Setup(c => c.PostMessageAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        _authState = new AuthState(
            _storage,
            _tokenManager.Object,
            _broadcastChannel.Object,
            Mock.Of<IQueryCacheService>(),
            NullLogger<AuthState>.Instance);
    }

    [Fact]
    public async Task GetPersistedRefreshTokenAsync_ReturnsPersistedValue()
    {
        SeedStoredToken("persisted-head");

        var result = await _authState.GetPersistedRefreshTokenAsync();

        Assert.Equal("persisted-head", result);
    }

    [Fact]
    public async Task GetPersistedRefreshTokenAsync_EmptyStore_ReturnsNullEvenWithInMemoryToken()
    {
        // Another tab logged out and cleared storage; the stale in-memory copy
        // must not resurrect the session.
        ((IAuthStateTokenMutator)_authState).SetTokens("access", "stale-in-memory");

        var result = await _authState.GetPersistedRefreshTokenAsync();

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPersistedRefreshTokenAsync_StorageUnavailable_FallsBackToInMemoryToken()
    {
        ((IAuthStateTokenMutator)_authState).SetTokens("access", "in-memory-token");
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ThrowsAsync(new JSException("interop unavailable"));

        var result = await _authState.GetPersistedRefreshTokenAsync();

        Assert.Equal("in-memory-token", result);
    }

    [Fact]
    public async Task Logout_DelegatesServerRevokeToTokenManager_AndClearsLocalState()
    {
        // The row-scoped /api/auth/logout only kills the head it is handed, so
        // the current-head resolution lives in the token manager's lock-held
        // revoke (TokenManagerTest pins which head value is sent). AuthState
        // makes no direct HTTP logout call and always completes locally.
        AllowStorageRemovals();
        ((IAuthStateTokenMutator)_authState).SetTokens("access", "in-memory");

        await _authState.Logout();

        _tokenManager.Verify(m => m.RevokeCurrentHeadAsync(), Times.Once);
        Assert.Empty(_httpHandler.Requests);
        Assert.Null(_authState.RefreshToken);
        Assert.Null(_authState.AccessToken);
        Assert.False(_authState.IsAuthenticated);
    }

    [Fact]
    public async Task RemoteLogout_DelegatesServerRevokeToTokenManager()
    {
        // A remote tab may hold a newer head than the one the originating tab
        // revoked (the origin's revoke raced a rotation), and its own in-flight
        // refresh could resurrect the session — so the remote-logout path must
        // re-resolve the current head under the refresh lock as well.
        AllowStorageRemovals();
        _broadcastChannel.Setup(c => c.InitializeAsync()).Returns(Task.CompletedTask);

        await _authState.InitializeAsync();
        _broadcastChannel.Raise(c => c.OnMessage += null, "logged-out");

        _tokenManager.Verify(m => m.RevokeCurrentHeadAsync(), Times.Once);
        Assert.Null(_authState.RefreshToken);
        Assert.Null(_authState.AccessToken);
    }

    private void SeedStoredToken(string token)
    {
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync(token);
    }

    private void AllowStorageRemovals()
    {
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns(ValueTask.FromResult(Mock.Of<IJSVoidResult>()));
    }

    private sealed class RecordingHttpMessageHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        /// <summary>Serialized request bodies, captured while the handler owns the request.</summary>
        public List<string?> RequestBodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
