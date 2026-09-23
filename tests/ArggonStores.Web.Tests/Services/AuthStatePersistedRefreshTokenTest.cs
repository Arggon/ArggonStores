using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-pos-multitab-token-cascade: the refresh token persisted under
/// <c>pos_refresh_token</c> is the cross-tab single source of truth. These tests
/// pin the <see cref="AuthState"/> half of that contract — reading the persisted
/// head (with the in-memory fallback only when storage is unavailable) and
/// revoking the persisted head on logout instead of a stale in-memory copy.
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
        _tokenManager
            .Setup(m => m.UpdateTokens(It.IsAny<string?>(), It.IsAny<string?>()))
            .Callback((string? accessToken, string? refreshToken) =>
                ((IAuthStateTokenMutator)_authState).SetTokens(accessToken, refreshToken));
        _broadcastChannel.Setup(c => c.PostMessageAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        _authState = new AuthState(
            _storage,
            new HttpClient(_httpHandler) { BaseAddress = new Uri("http://localhost/") },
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
    public async Task Logout_RevokesPersistedHead_NotStaleInMemoryCopy()
    {
        AllowStorageRemovals();
        ((IAuthStateTokenMutator)_authState).SetTokens("access", "stale-in-memory");
        SeedStoredToken("rotated-head");

        await _authState.Logout();

        var request = Assert.Single(_httpHandler.Requests);
        Assert.Equal("/api/auth/logout", request.RequestUri?.PathAndQuery);
        Assert.Contains("rotated-head", _httpHandler.RequestBodies[0]);
        Assert.DoesNotContain("stale-in-memory", _httpHandler.RequestBodies[0]);
        Assert.Null(_authState.RefreshToken);
        Assert.Null(_authState.AccessToken);
    }

    [Fact]
    public async Task Logout_StorageUnavailable_FallsBackToInMemoryToken()
    {
        AllowStorageRemovals();
        ((IAuthStateTokenMutator)_authState).SetTokens("access", "in-memory-token");
        _localStorage.Mock
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ThrowsAsync(new JSException("interop unavailable"));

        await _authState.Logout();

        var request = Assert.Single(_httpHandler.Requests);
        Assert.Contains("in-memory-token", _httpHandler.RequestBodies[0]);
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
