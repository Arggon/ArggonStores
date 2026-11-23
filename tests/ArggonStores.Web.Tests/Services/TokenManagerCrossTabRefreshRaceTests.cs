using System.Net;
using System.Text.Json;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Moq;

namespace ArggonStores.Web.Tests.Services;


















public class TokenManagerCrossTabRefreshRaceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Skip
    };

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task SimultaneousRefreshes_WithoutCrossTabMutex_BothTabsPostSameUnrotatedHead()
    {




        var handler = new RotatingRefreshHandler(gateRequests: true);
        var (tabs, storage) = await CreateTabsAsync(2, handler, FakeCrossTabLock.Mode.Inline);

        var tab1 = tabs[0].TokenManager.RefreshAsync();
        await handler.WaitForRefreshBodiesAsync(1).WaitAsync(TestTimeout);
        var tab2 = tabs[1].TokenManager.RefreshAsync();
        await handler.WaitForRefreshBodiesAsync(2).WaitAsync(TestTimeout);

        var bodies = handler.RefreshBodies;
        Assert.Equal(2, bodies.Count);
        Assert.Contains("head-0", bodies[0]);
        Assert.Contains("head-0", bodies[1]);

        handler.ReleaseGate();
        Assert.True(await tab1.WaitAsync(TestTimeout));
        Assert.True(await tab2.WaitAsync(TestTimeout));
        await DisposeAllAsync(tabs);
    }

    [Fact]
    public async Task SimultaneousRefreshes_WithCrossTabMutex_SecondTabPostsRotatedHead()
    {



        var handler = new RotatingRefreshHandler(gateRequests: false);
        var (tabs, storage) = await CreateTabsAsync(2, handler, FakeCrossTabLock.Mode.Serializing);

        var refreshes = tabs.Select(t => t.TokenManager.RefreshAsync()).ToArray();
        var results = await Task.WhenAll(refreshes).WaitAsync(TestTimeout);

        Assert.All(results, r => Assert.True(r));
        var bodies = handler.RefreshBodies;
        Assert.Equal(2, bodies.Count);
        Assert.Contains("head-0", bodies[0]);
        Assert.Contains("head-1", bodies[1]);
        Assert.DoesNotContain("head-0", bodies[1]);


        var accessTokens = tabs.Select(t => t.AuthState.AccessToken).ToList();
        Assert.All(accessTokens, t => Assert.NotNull(t));
        Assert.Equal(accessTokens.Count, accessTokens.Distinct().Count());
        Assert.Equal("head-2", storage.Storage[AuthState.RefreshTokenStorageKey]);
        await DisposeAllAsync(tabs);
    }

    [Fact]
    public async Task SimultaneousHardLoadsInThreeTabs_NoHeadIsEverPresentedTwice()
    {





        const int tabCount = 3;
        var handler = new RotatingRefreshHandler(gateRequests: false);
        var (tabs, storage) = await CreateTabsAsync(tabCount, handler, FakeCrossTabLock.Mode.Serializing);

        var refreshes = tabs.Select(t => t.TokenManager.RefreshAsync()).ToArray();
        var results = await Task.WhenAll(refreshes).WaitAsync(TestTimeout);

        Assert.All(results, r => Assert.True(r));
        var bodies = handler.RefreshBodies;
        Assert.Equal(tabCount, bodies.Count);
        for (var i = 0; i < tabCount; i++)
        {
            Assert.Contains($"head-{i}", bodies[i]);
            if (i > 0)
                Assert.DoesNotContain($"head-{i - 1}", bodies[i]);
        }


        var accessTokens = tabs.Select(t => t.AuthState.AccessToken).ToList();
        Assert.All(accessTokens, t => Assert.NotNull(t));
        Assert.Equal(tabCount, accessTokens.Distinct().Count());
        Assert.Equal($"head-{tabCount}", storage.Storage[AuthState.RefreshTokenStorageKey]);
        await DisposeAllAsync(tabs);
    }

    [Fact]
    public async Task SequentialCrossTabRefresh_StillAdoptsTheRotatedHead()
    {



        var handler = new RotatingRefreshHandler(gateRequests: false);
        var (tabs, storage) = await CreateTabsAsync(2, handler, FakeCrossTabLock.Mode.Serializing);

        Assert.True(await tabs[0].TokenManager.RefreshAsync().WaitAsync(TestTimeout));
        Assert.True(await tabs[1].TokenManager.RefreshAsync().WaitAsync(TestTimeout));

        var bodies = handler.RefreshBodies;
        Assert.Equal(2, bodies.Count);
        Assert.Contains("head-0", bodies[0]);
        Assert.Contains("head-1", bodies[1]);
        Assert.DoesNotContain("head-0", bodies[1]);
        Assert.Equal("head-2", storage.Storage[AuthState.RefreshTokenStorageKey]);
        await DisposeAllAsync(tabs);
    }







    private static async Task<(List<TestTab> Tabs, FakeLocalStorageModule Storage)>
        CreateTabsAsync(int tabCount, RotatingRefreshHandler handler, FakeCrossTabLock.Mode lockMode)
    {
        var storageModule = new FakeLocalStorageModule();
        var crossTabLock = new FakeCrossTabLock(lockMode);
        var tabs = new List<TestTab>();

        for (var i = 0; i < tabCount; i++)
        {
            var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
            jsRuntime
                .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
                .ReturnsAsync(storageModule.Object);
            var storage = new LocalStorage(jsRuntime.Object);

            var broadcast = new Mock<IBroadcastChannelService>();
            var queryCache = new Mock<IQueryCacheService>();

            AuthState? authStateHolder = null;
            var services = new ServiceCollection();
            services.AddSingleton<IAuthState>(_ => authStateHolder!);
            var provider = services.BuildServiceProvider();

            var tokenManager = new TokenManager(
                new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") },
                provider,
                JsonOptions,
                crossTabLock);
            authStateHolder = new AuthState(
                storage,
                tokenManager,
                broadcast.Object,
                queryCache.Object,
                NullLogger<AuthState>.Instance);

            tabs.Add(new TestTab(authStateHolder, tokenManager, provider));
        }



        _ = await storageModule.HandleSetItem(
            new object?[] { AuthState.RefreshTokenStorageKey, "head-0" });
        return (tabs, storageModule);
    }






    private sealed record TestTab(AuthState AuthState, TokenManager TokenManager, ServiceProvider Provider);

    private static async Task DisposeAllAsync(List<TestTab> tabs)
    {
        foreach (var tab in tabs)
        {
            await tab.AuthState.DisposeAsync();
            tab.Provider.Dispose();
        }
    }








    private sealed class RotatingRefreshHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource? _gate;
        private readonly object _bodiesGate = new();
        private readonly List<string> _refreshBodies = new();
        private readonly List<(int Count, TaskCompletionSource Signal)> _bodyWaits = new();
        private int _rotations;

        public RotatingRefreshHandler(bool gateRequests)
        {
            if (gateRequests)
                _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public IReadOnlyList<string> RefreshBodies
        {
            get
            {
                lock (_bodiesGate)
                {
                    return _refreshBodies.ToArray();
                }
            }
        }

        public void ReleaseGate() => _gate?.TrySetResult();

        public Task WaitForRefreshBodiesAsync(int count)
        {
            lock (_bodiesGate)
            {
                if (_refreshBodies.Count >= count)
                    return Task.CompletedTask;
                var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _bodyWaits.Add((count, signal));
                return signal.Task;
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.PathAndQuery == "/api/auth/refresh")
            {
                var body = await request.Content.ReadAsStringAsync(cancellationToken);
                TaskCompletionSource[] completed;
                lock (_bodiesGate)
                {
                    _refreshBodies.Add(body);
                    completed = _bodyWaits
                        .Where(w => _refreshBodies.Count >= w.Count)
                        .Select(w => w.Signal)
                        .ToArray();
                    _bodyWaits.RemoveAll(w => _refreshBodies.Count >= w.Count);
                }

                foreach (var signal in completed)
                    signal.TrySetResult();

                if (_gate is { Task.IsCompleted: false })
                    await _gate.Task.WaitAsync(TestTimeout, cancellationToken);

                var next = Interlocked.Increment(ref _rotations);
                return RefreshSuccessJson($"access-{next}", $"head-{next}");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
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
    }
}
