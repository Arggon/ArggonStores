using System.Net;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;


























public class CustomerSessionCrossTabRefreshRaceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task SimultaneousBootstraps_WithoutCrossTabMutex_SecondTabReplaysTheRotatedCookie()
    {




        var handler = new RotatingAccountHandler(parkPosts: true);
        var tabs = CreateTabs(2, handler, FakeCrossTabLock.Mode.Inline, hasHint: true);

        var tab1 = tabs[0].InitializeAsync();
        await handler.WaitForRefreshPostsAsync(1).WaitAsync(TestTimeout);
        var tab2 = tabs[1].InitializeAsync();
        await handler.WaitForRefreshPostsAsync(2).WaitAsync(TestTimeout);

        Assert.Equal(["head-0", "head-0"], handler.PresentedCookies);

        handler.ProcessArrivedPosts();
        await Task.WhenAll(tab1, tab2).WaitAsync(TestTimeout);

        Assert.True(handler.ReuseDetected);
        Assert.Null(handler.JarSessionCookie);
        Assert.True(tabs[0].IsAuthenticated);
        Assert.Equal("access-1", tabs[0].AccessToken);
        Assert.False(tabs[1].IsAuthenticated);
        Assert.Equal(CustomerSessionRestoreStatus.Guest, tabs[1].RestoreStatus);
    }

    [Fact]
    public async Task SimultaneousBootstraps_WithCrossTabMutex_BothTabsAuthenticateAndTheFamilySurvives()
    {



        var handler = new RotatingAccountHandler(parkPosts: false);
        var tabs = CreateTabs(2, handler, FakeCrossTabLock.Mode.Serializing, hasHint: true);

        var bootstraps = tabs.Select(t => t.InitializeAsync()).ToArray();
        await Task.WhenAll(bootstraps).WaitAsync(TestTimeout);

        Assert.False(handler.ReuseDetected);
        Assert.Equal(["head-0", "head-1"], handler.PresentedCookies);
        Assert.Equal("head-2", handler.JarSessionCookie);
        Assert.All(tabs, t => Assert.True(t.IsAuthenticated));
        Assert.Equal(["access-1", "access-2"], tabs.Select(t => t.AccessToken).ToArray());
    }

    [Fact]
    public async Task SimultaneousMidSessionRefreshes_WithoutCrossTabMutex_FamilyRevoked()
    {


        var handler = new RotatingAccountHandler(parkPosts: true);
        var tabs = CreateTabs(2, handler, FakeCrossTabLock.Mode.Inline, hasHint: true);
        foreach (var tab in tabs)
            tab.ApplySignIn("stale-token", AnyCustomer());

        var refresh1 = tabs[0].TrySilentRefreshAsync(CancellationToken.None);
        await handler.WaitForRefreshPostsAsync(1).WaitAsync(TestTimeout);
        var refresh2 = tabs[1].TrySilentRefreshAsync(CancellationToken.None);
        await handler.WaitForRefreshPostsAsync(2).WaitAsync(TestTimeout);

        Assert.Equal(["head-0", "head-0"], handler.PresentedCookies);

        handler.ProcessArrivedPosts();
        var results = await Task.WhenAll(refresh1, refresh2).WaitAsync(TestTimeout);

        Assert.True(results[0]);
        Assert.False(results[1]);
        Assert.True(handler.ReuseDetected);
        Assert.Null(handler.JarSessionCookie);
        Assert.True(tabs[0].IsAuthenticated);
        Assert.Equal("access-1", tabs[0].AccessToken);
        Assert.False(tabs[1].IsAuthenticated);
        Assert.Equal(CustomerSessionRestoreStatus.Guest, tabs[1].RestoreStatus);
    }

    [Fact]
    public async Task SimultaneousMidSessionRefreshes_WithCrossTabMutex_EveryExchangePresentsTheCurrentHead()
    {



        var handler = new RotatingAccountHandler(parkPosts: false);
        var tabs = CreateTabs(2, handler, FakeCrossTabLock.Mode.Serializing, hasHint: true);
        foreach (var tab in tabs)
            tab.ApplySignIn("stale-token", AnyCustomer());

        var refreshes = tabs.Select(t => t.TrySilentRefreshAsync(CancellationToken.None)).ToArray();
        var results = await Task.WhenAll(refreshes).WaitAsync(TestTimeout);

        Assert.All(results, r => Assert.True(r));
        Assert.False(handler.ReuseDetected);
        Assert.Equal(["head-0", "head-1"], handler.PresentedCookies);
        Assert.Equal("head-2", handler.JarSessionCookie);
        Assert.All(tabs, t => Assert.True(t.IsAuthenticated));
        Assert.Equal(["access-1", "access-2"], tabs.Select(t => t.AccessToken).ToArray());
    }








    private static List<CustomerSessionState> CreateTabs(
        int tabCount, RotatingAccountHandler handler, FakeCrossTabLock.Mode lockMode, bool hasHint)
    {
        var crossTabLock = new FakeCrossTabLock(lockMode);
        var tabs = new List<CustomerSessionState>();

        for (var i = 0; i < tabCount; i++)
        {
            var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
            tabs.Add(new CustomerSessionState(
                httpClient,
                JsonOptions,
                NullLogger<CustomerSessionState>.Instance,
                new FakeSessionHint(hasHint),
                crossTabLock));
        }

        return tabs;
    }

    private static CustomerDto AnyCustomer() => new() { Id = Guid.NewGuid(), Email = "jane@test.com", FullName = "Jane" };













    private sealed class RotatingAccountHandler : HttpMessageHandler
    {
        private readonly bool _parkPosts;
        private readonly object _gate = new();
        private readonly List<(string? Presented, TaskCompletionSource<HttpResponseMessage> Reply)> _parked = new();
        private readonly List<(int Count, TaskCompletionSource Signal)> _postWaits = new();
        private readonly List<string?> _presented = new();
        private int _rotations;

        public RotatingAccountHandler(bool parkPosts) => _parkPosts = parkPosts;


        public string? JarSessionCookie { get; private set; } = "head-0";


        public IReadOnlyList<string?> PresentedCookies
        {
            get { lock (_gate) { return _presented.ToArray(); } }
        }

        public bool ReuseDetected { get; private set; }

        public Task WaitForRefreshPostsAsync(int count)
        {
            lock (_gate)
            {
                if (_presented.Count >= count)
                    return Task.CompletedTask;
                var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _postWaits.Add((count, signal));
                return signal.Task;
            }
        }







        public void ProcessArrivedPosts()
        {
            List<(string? Presented, TaskCompletionSource<HttpResponseMessage> Reply)> batch;
            lock (_gate)
            {
                batch = _parked.ToList();
                _parked.Clear();
            }

            foreach (var (presented, reply) in batch)
            {
                if (!string.IsNullOrEmpty(presented) && presented == JarSessionCookie)
                {
                    var next = Interlocked.Increment(ref _rotations);
                    JarSessionCookie = $"head-{next}";
                    reply.TrySetResult(Json(HttpStatusCode.OK, new CustomerRefreshResponse
                    {
                        AccessToken = $"access-{next}",
                        Customer = AnyCustomer()
                    }));
                }
                else
                {
                    ReuseDetected = true;
                    JarSessionCookie = null;
                    reply.TrySetResult(Json(HttpStatusCode.Unauthorized, new { error = "Invalid refresh token" }));
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var endpoint = request.RequestUri!.AbsolutePath.TrimStart('/');

            if (request.Method == HttpMethod.Post && endpoint == "api/account/refresh")
            {
                string? presented;
                TaskCompletionSource<HttpResponseMessage> reply;
                TaskCompletionSource[] completed;
                lock (_gate)
                {


                    presented = JarSessionCookie;
                    _presented.Add(presented);
                    reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    _parked.Add((presented, reply));
                    completed = _postWaits
                        .Where(w => _presented.Count >= w.Count)
                        .Select(w => w.Signal)
                        .ToArray();
                    _postWaits.RemoveAll(w => _presented.Count >= w.Count);
                }

                foreach (var signal in completed)
                    signal.TrySetResult();

                if (_parkPosts)
                    return reply.Task;

                ProcessArrivedPosts();
                return reply.Task;
            }

            if (request.Method == HttpMethod.Get && endpoint == "api/account/antiforgery/token")
                return Task.FromResult(Json(HttpStatusCode.OK, new AntiforgeryTokenResponse { Token = "csrf", HeaderName = "X-CSRF-TOKEN" }));

            if (request.Method == HttpMethod.Get && endpoint == "api/account/me")
                return Task.FromResult(Json(HttpStatusCode.OK, AnyCustomer()));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Json(HttpStatusCode status, object payload) => new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), System.Text.Encoding.UTF8, "application/json")
        };
    }
}
