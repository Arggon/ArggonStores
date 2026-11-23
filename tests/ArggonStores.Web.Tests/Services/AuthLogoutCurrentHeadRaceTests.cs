using System.Net;
using System.Text.Json;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Services;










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



        AuthState? authStateHolder = null;
        var services = new ServiceCollection();
        services.AddSingleton<IAuthState>(_ => authStateHolder!);
        using var provider = services.BuildServiceProvider();

        var tokenManager = new TokenManager(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") },
            provider,
            JsonOptions,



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


            var refresh = tokenManager.RefreshAsync();
            await handler.WaitForRequestEnteredAsync();

            var logout = authState.Logout();
            Assert.False(logout.IsCompleted);



            handler.ReleaseRequest();
            var refreshed = await refresh;
            await logout;

            Assert.True(refreshed);
            var logoutRequest = Assert.Single(handler.Requests, r => r.RequestUri?.PathAndQuery == "/api/auth/logout");
            var logoutBody = handler.RequestBodies[handler.Requests.IndexOf(logoutRequest)];
            Assert.Contains("new-refresh", logoutBody);
            Assert.DoesNotContain("old-head", logoutBody);


            Assert.Null(authState.AccessToken);
            Assert.Null(authState.RefreshToken);
            Assert.False(authState.IsAuthenticated);
        }
        finally
        {
            await authState.DisposeAsync();
        }
    }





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
