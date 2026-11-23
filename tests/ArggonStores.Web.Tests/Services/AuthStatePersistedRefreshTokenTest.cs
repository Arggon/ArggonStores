using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Services;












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


        public List<string?> RequestBodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
