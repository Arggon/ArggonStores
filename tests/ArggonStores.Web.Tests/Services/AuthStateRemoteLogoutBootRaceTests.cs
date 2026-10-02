using System.Net;
using System.Text.Json;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// task-remote-logout-stale-shell, boot-race half: the cross-tab broadcast
/// subscription is live <b>before</b> the boot restore's renewal await, so a
/// sibling tab's <c>logged-out</c> broadcast can land while
/// <see cref="AuthState.InitializeAsync"/> is still restoring the session.
/// Without the remote-logout latch, the restore's own result (User/StoreId)
/// would resurrect the session right after <c>HandleRemoteLogoutAsync</c>
/// cleared it — the receiving tab would come up on a half-restored stale
/// session instead of a clean login redirect.
/// </summary>
public class AuthStateRemoteLogoutBootRaceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip
    };

    /// <summary>
    /// Contract-level race with the token manager faked: the remote logout
    /// completes while the restore is gated, then the restore result arrives —
    /// the continuation must discard it (User stays null, storage stays empty).
    /// </summary>
    [Fact]
    public async Task RemoteLogout_DuringBootRestore_RestoreDoesNotResurrectSession()
    {
        var storage = await CreateStorageWithPersistedHeadAsync("persisted-head");
        var broadcast = CreateBroadcastMock();
        var queryCache = new Mock<IQueryCacheService>();

        AuthState? authStateHolder = null;
        var services = new ServiceCollection();
        services.AddSingleton<IAuthState>(_ => authStateHolder!);
        using var provider = services.BuildServiceProvider();

        var tokenManager = new Mock<ITokenManager>();
        tokenManager.Setup(m => m.RevokeCurrentHeadAsync()).Returns(Task.CompletedTask);
        tokenManager
            .Setup(m => m.UpdateTokens(It.IsAny<string?>(), It.IsAny<string?>()))
            .Callback((string? accessToken, string? refreshToken) =>
                ((IAuthStateTokenMutator)authStateHolder!).SetTokens(accessToken, refreshToken));

        // Gate the boot restore so the broadcast lands while InitializeAsync is
        // suspended inside the restore await (subscription already live).
        var restoreGate = new TaskCompletionSource<RefreshResponse?>(TaskCreationOptions.RunContinuationsAsynchronously);
        tokenManager
            .Setup(m => m.RefreshForRestoreAsync(It.IsAny<CancellationToken>()))
            .Returns(restoreGate.Task);

        authStateHolder = new AuthState(
            storage,
            tokenManager.Object,
            broadcast.Object,
            queryCache.Object,
            NullLogger<AuthState>.Instance);
        var authState = authStateHolder;

        try
        {
            var initTask = authState.InitializeAsync();
            Assert.False(initTask.IsCompleted);

            broadcast.Raise(c => c.OnMessage += null, "logged-out");

            restoreGate.SetResult(new RefreshResponse
            {
                AccessToken = "late-access",
                RefreshToken = "late-refresh",
                User = new UserDto { Username = "cajero", FullName = "Cajero Test", Role = "Cashier" }
            });
            await initTask;

            Assert.Null(authState.User);
            Assert.Null(authState.StoreId);
            Assert.Null(authState.AccessToken);
            Assert.Null(authState.RefreshToken);
            Assert.False(authState.IsAuthenticated);
            // The cleared store stays authoritative — no persisted head restored.
            Assert.Null(await authState.GetPersistedRefreshTokenAsync());

            tokenManager.Verify(m => m.RevokeCurrentHeadAsync(), Times.Once);
        }
        finally
        {
            await authState.DisposeAsync();
        }
    }

    /// <summary>
    /// Full production interleaving with the real <see cref="TokenManager"/>
    /// (AuthLogoutCurrentHeadRaceTests scaffolding): the boot refresh completes
    /// FIRST (applies the rotated head), the remote logout's lock-held revoke
    /// then re-resolves and revokes that rotated head, and the restore
    /// continuation must still not resurrect the cleared session.
    /// </summary>
    [Fact]
    public async Task RemoteLogout_DuringBootRestore_RealTokenManager_RevokesRotatedHead_AndDoesNotResurrect()
    {
        var handler = new GatedHandler();
        var storage = await CreateStorageWithPersistedHeadAsync("old-head");
        var broadcast = CreateBroadcastMock();
        var queryCache = new Mock<IQueryCacheService>();

        AuthState? authStateHolder = null;
        var services = new ServiceCollection();
        services.AddSingleton<IAuthState>(_ => authStateHolder!);
        using var provider = services.BuildServiceProvider();

        var tokenManager = new TokenManager(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") },
            provider,
            JsonOptions,
            // Inline (degraded) cross-tab lock: the race under test is decided by
            // the in-tab single-flight lock, identical when the mutex is absent.
            new FakeCrossTabLock());
        authStateHolder = new AuthState(
            storage,
            tokenManager,
            broadcast.Object,
            queryCache.Object,
            NullLogger<AuthState>.Instance);
        var authState = authStateHolder;

        try
        {
            var initTask = authState.InitializeAsync();
            await handler.WaitForRequestEnteredAsync();

            // The "logged-out" broadcast lands while the boot refresh is in
            // flight; its revoke queues on the single-flight lock.
            broadcast.Raise(c => c.OnMessage += null, "logged-out");

            handler.ReleaseRequest();
            await initTask;

            // The lock-held revoke hands /api/auth/logout the ROTATED head
            // (bug-logout-revokes-a-stale-persisted-refresh-head contract).
            await WaitUntil.WaitUntilAsync(
                () => handler.Snapshot().Any(r => r.RequestUri?.PathAndQuery == "/api/auth/logout"),
                description: "remote-logout revoke reached /api/auth/logout");
            var logoutRequest = Assert.Single(
                handler.Snapshot(),
                r => r.RequestUri?.PathAndQuery == "/api/auth/logout");
            Assert.Contains("new-refresh", logoutRequest.Body);
            Assert.DoesNotContain("old-head", logoutRequest.Body);

            // The remote-logout clear lands after the revoke; wait for it so the
            // cleared-session asserts stay deterministic.
            await WaitUntil.WaitUntilAsync(
                () => authState.AccessToken is null && authState.RefreshToken is null,
                description: "remote logout cleared the in-memory tokens");

            Assert.Null(authState.User);
            Assert.Null(authState.StoreId);
            Assert.False(authState.IsAuthenticated);
            Assert.Null(await authState.GetPersistedRefreshTokenAsync());
        }
        finally
        {
            await authState.DisposeAsync();
        }
    }

    private static async Task<LocalStorage> CreateStorageWithPersistedHeadAsync(string persistedHead)
    {
        var localStorage = new FakeLocalStorageModule();
        // The fake fakes only getItem/setItem; wire removeItem so a removal
        // actually drops the key from the shared in-memory store (the empty
        // store is the authoritative cleared-session state these tests pin).
        localStorage.Mock
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns((string _, object?[]? args) =>
            {
                if (args is [{ } key, ..])
                {
                    localStorage.Remove(key.ToString() ?? string.Empty);
                }
                return ValueTask.FromResult(Mock.Of<IJSVoidResult>());
            });
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);
        var storage = new LocalStorage(jsRuntime.Object);
        await storage.SetItemAsync(AuthState.RefreshTokenStorageKey, persistedHead);
        return storage;
    }

    private static Mock<IBroadcastChannelService> CreateBroadcastMock()
    {
        var broadcast = new Mock<IBroadcastChannelService>();
        broadcast.Setup(c => c.InitializeAsync()).Returns(Task.CompletedTask);
        broadcast.Setup(c => c.PostMessageAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        return broadcast;
    }

    /// <summary>
    /// Records every request and its body (snapshot-safe under concurrent
    /// completions); gates the FIRST request (the boot refresh) behind a signal
    /// so the broadcast can be raised while it is in flight.
    /// </summary>
    private sealed class GatedHandler : HttpMessageHandler
    {
        private readonly object _gate = new();
        private readonly TaskCompletionSource _requestEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<HttpRequestMessage> _requests = new();
        private readonly List<string?> _bodies = new();
        private int _requestsSeen;

        public Task WaitForRequestEnteredAsync() => _requestEntered.Task;

        public void ReleaseRequest() => _release.TrySetResult();

        public IReadOnlyList<(Uri? RequestUri, string? Body)> Snapshot()
        {
            lock (_gate)
            {
                return _requests.Zip(_bodies, (r, b) => (r.RequestUri, b)).ToList();
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (_gate)
            {
                _requests.Add(request);
                _bodies.Add(body);
            }
            if (Interlocked.Increment(ref _requestsSeen) == 1)
            {
                _requestEntered.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new
                    {
                        accessToken = "new-access",
                        refreshToken = "new-refresh",
                        user = new { id = Guid.NewGuid().ToString(), storeId = (string?)null, username = "test", fullName = "Test User", role = "Admin" }
                    }),
                    System.Text.Encoding.UTF8,
                    "application/json")
            };
        }
    }
}
