using System.Net;
using System.Text.Json;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// bug-logout-revokes-a-stale-persisted-refresh-head, full repro with the real
/// AuthState + TokenManager wiring (only the JS/storage and broadcast seams are
/// faked): <c>/api/auth/logout</c> revokes only the presented row, so a logout
/// that races an in-flight refresh must wait for the single-flight lock and hand
/// the endpoint the <b>rotated</b> persisted head — revoking the stale
/// pre-rotation head would leave the live head alive server-side for
/// RefreshTokenExpiryDays.
/// </summary>
public class AuthLogoutCurrentHeadRaceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip
    };

    [Fact]
    public async Task Logout_WhileRefreshInFlight_WaitsAndRevokesRotatedHead()
    {
        var handler = new GatedHandler();

        var localStorage = new FakeLocalStorageModule();
        localStorage.Mock
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns(ValueTask.FromResult(Mock.Of<IJSVoidResult>()));
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);
        var storage = new LocalStorage(jsRuntime.Object);
        await storage.SetItemAsync(AuthState.RefreshTokenStorageKey, "old-head");

        var broadcast = new Mock<IBroadcastChannelService>();
        broadcast.Setup(c => c.PostMessageAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        var queryCache = new Mock<IQueryCacheService>();

        // AuthState needs the TokenManager, the TokenManager needs a provider that
        // resolves IAuthState — break the cycle with a holder registration.
        AuthState? authStateHolder = null;
        var services = new ServiceCollection();
        services.AddSingleton<IAuthState>(_ => authStateHolder!);
        using var provider = services.BuildServiceProvider();

        var tokenManager = new TokenManager(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") },
            provider,
            JsonOptions,
            // Inline (degraded) cross-tab lock: this test pins the logout-vs-refresh
            // race on the in-tab single-flight lock, which must hold identically
            // when the cross-tab mutex is unavailable.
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
            // Refresh in flight with the persisted head "old-head" (gated before
            // the response arrives).
            var refresh = tokenManager.RefreshAsync();
            await handler.WaitForRequestEnteredAsync();

            var logout = authState.Logout();
            Assert.False(logout.IsCompleted);

            // The refresh completes and applies the rotated head; only then may
            // the logout proceed and revoke the CURRENT head.
            handler.ReleaseRequest();
            var refreshed = await refresh;
            await logout;

            Assert.True(refreshed);
            var logoutRequest = Assert.Single(handler.Requests, r => r.RequestUri?.PathAndQuery == "/api/auth/logout");
            var logoutBody = handler.RequestBodies[handler.Requests.IndexOf(logoutRequest)];
            Assert.Contains("new-refresh", logoutBody);
            Assert.DoesNotContain("old-head", logoutBody);

            // Local session cleared after the revoke.
            Assert.Null(authState.AccessToken);
            Assert.Null(authState.RefreshToken);
            Assert.False(authState.IsAuthenticated);
        }
        finally
        {
            await authState.DisposeAsync();
        }
    }

    /// <summary>
    /// Records every request and its body; gates the FIRST request (the refresh)
    /// behind a signal so the logout can be started while it is in flight.
    /// </summary>
    private sealed class GatedHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource _requestEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _requestsSeen;

        public List<HttpRequestMessage> Requests { get; } = new();
        public List<string?> RequestBodies { get; } = new();

        public Task WaitForRequestEnteredAsync() => _requestEntered.Task;

        public void ReleaseRequest() => _release.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            RequestBodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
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
