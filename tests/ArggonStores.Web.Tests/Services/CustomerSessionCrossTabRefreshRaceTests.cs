using System.Net;
using System.Text.Json;
using ArggonStores.Shared.Account;
using ArggonStores.Web.Services;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// task-spec130-crosstab-scenario — the customer-session analog of the staff
/// <see cref="TokenManagerCrossTabRefreshRaceTests"/>: every storefront tab shares the
/// one HttpOnly session cookie, and two tabs renewing in the same instant each POST the
/// same cookie value. The server reads the second POST as a replay of the token the
/// first tab just rotated (spec-refresh-tokens-089 reuse detection,
/// <c>RefreshTokenService.ValidateAndRotateAsync</c>) and revokes the whole customer
/// family: <c>AccountController.Refresh</c> answers 401, deletes the session cookie,
/// and every tab and device of the shopper is signed out. There is no idempotent
/// second-answer and no 409 — replay is a family revocation.
///
/// The cross-tab Web Locks mutex serializes the exchanges; the second tab's POST then
/// presents the cookie the first one rotated to (the browser applies the first
/// response's Set-Cookie before the mutex releases), so reuse detection never fires.
/// Unlike the staff flow there is no post-lock re-validation possible: the cookie is
/// HttpOnly, so a tab cannot even observe that a sibling rotated it — the mutex is the
/// only cross-tab guarantee.
///
/// Test seams: <see cref="FakeCrossTabLock"/> models the platform mutex (Serializing =
/// what navigator.locks enforces; Inline = the degraded no-navigator.locks path, which
/// is the pre-mutex behavior by contract); the shared
/// <see cref="RotatingAccountHandler"/> models the browser cookie jar — it attaches the
/// jar's current head to each POST at ARRIVAL (cookie semantics: attach at send time)
/// and the server logic then validates against the jar at processing time.
/// </summary>
public class CustomerSessionCrossTabRefreshRaceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task SimultaneousBootstraps_WithoutCrossTabMutex_SecondTabReplaysTheRotatedCookie()
    {
        // The pinned race (degraded/no-mutex mode): two tabs hard-load in the same
        // instant, both POST the same unrotated cookie; the second presentation is a
        // replay — reuse detection revokes the family, the second tab lands as guest
        // and the first tab's session is dead server-side too.
        var handler = new RotatingAccountHandler(parkPosts: true);
        var tabs = CreateTabs(2, handler, FakeCrossTabLock.Mode.Inline, hasHint: true);

        var tab1 = tabs[0].InitializeAsync();
        await handler.WaitForRefreshPostsAsync(1).WaitAsync(TestTimeout);
        var tab2 = tabs[1].InitializeAsync();
        await handler.WaitForRefreshPostsAsync(2).WaitAsync(TestTimeout);

        Assert.Equal(["head-0", "head-0"], handler.PresentedCookies);

        handler.ProcessArrivedPosts();
        await Task.WhenAll(tab1, tab2).WaitAsync(TestTimeout);

        Assert.True(handler.ReuseDetected); // reuse detection fired — family revoked
        Assert.Null(handler.JarSessionCookie); // the API deleted the session cookie
        Assert.True(tabs[0].IsAuthenticated); // tab 1's exchange won
        Assert.Equal("access-1", tabs[0].AccessToken);
        Assert.False(tabs[1].IsAuthenticated); // tab 2's replay was rejected
        Assert.Equal(CustomerSessionRestoreStatus.Guest, tabs[1].RestoreStatus);
    }

    [Fact]
    public async Task SimultaneousBootstraps_WithCrossTabMutex_BothTabsAuthenticateAndTheFamilySurvives()
    {
        // The fix: the mutex serializes the two exchanges, so the second POST presents
        // the cookie the first one rotated to — reuse detection never fires and both
        // tabs end authenticated with their own per-tab access token.
        var handler = new RotatingAccountHandler(parkPosts: false);
        var tabs = CreateTabs(2, handler, FakeCrossTabLock.Mode.Serializing, hasHint: true);

        var bootstraps = tabs.Select(t => t.InitializeAsync()).ToArray();
        await Task.WhenAll(bootstraps).WaitAsync(TestTimeout);

        Assert.False(handler.ReuseDetected);
        Assert.Equal(["head-0", "head-1"], handler.PresentedCookies);
        Assert.Equal("head-2", handler.JarSessionCookie);
        Assert.All(tabs, t => Assert.True(t.IsAuthenticated));
        Assert.Equal(["access-1", "access-2"], tabs.Select(t => t.AccessToken).ToArray()); // per-tab, distinct
    }

    [Fact]
    public async Task SimultaneousMidSessionRefreshes_WithoutCrossTabMutex_FamilyRevoked()
    {
        // Mid-session variant: two tabs' silent refreshes (concurrent 401s) race on the
        // same cookie without the mutex — same replay, same family revocation.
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
        Assert.False(tabs[1].IsAuthenticated); // genuine 401 rejection ends the session
        Assert.Equal(CustomerSessionRestoreStatus.Guest, tabs[1].RestoreStatus);
    }

    [Fact]
    public async Task SimultaneousMidSessionRefreshes_WithCrossTabMutex_EveryExchangePresentsTheCurrentHead()
    {
        // The fix, mid-session: the mutex serializes the exchanges, so each tab
        // presents the head the previous one rotated to and the family survives. Access
        // tokens stay per-tab (never broadcast), exactly like the staff flow.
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

    /// <summary>
    /// Builds <paramref name="tabCount"/> independent "tabs": each gets its own
    /// <see cref="CustomerSessionState"/> (its own in-memory access token and in-tab
    /// single-flight lock) over the SAME handler — the shared server plus the shared
    /// browser cookie jar — and one shared cross-tab lock instance of the requested
    /// mode (one browser's navigator.locks).
    /// </summary>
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

    /// <summary>
    /// The shared "browser + server" seam. The jar's <c>SessionCookie</c> is the
    /// HttpOnly session cookie every tab shares. Each refresh POST records the jar's
    /// current value at ARRIVAL (a real browser attaches cookies at send time) and the
    /// server logic validates the presentation against the jar when the request is
    /// processed: a match rotates (new cookie via the response), a mismatch is the
    /// reuse-detection replay — 401, cookie deleted, family revoked, exactly
    /// <c>AccountController.Refresh</c> + <c>ValidateAndRotateAsync</c>.
    /// With <paramref name="parkPosts"/> the POSTs are held in arrival order until
    /// <see cref="ProcessArrivedPosts"/> so a test can hold several tabs' requests in
    /// flight at the same instant.
    /// </summary>
    private sealed class RotatingAccountHandler : HttpMessageHandler
    {
        private readonly bool _parkPosts;
        private readonly object _gate = new();
        private readonly List<(string? Presented, TaskCompletionSource<HttpResponseMessage> Reply)> _parked = new();
        private readonly List<(int Count, TaskCompletionSource Signal)> _postWaits = new();
        private readonly List<string?> _presented = new();
        private int _rotations;

        public RotatingAccountHandler(bool parkPosts) => _parkPosts = parkPosts;

        /// <summary>The shared cookie jar (starts at the unrotated head).</summary>
        public string? JarSessionCookie { get; private set; } = "head-0";

        /// <summary>Cookie value each refresh POST presented, in arrival order.</summary>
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

        /// <summary>
        /// Processes every parked POST in arrival order — the server-side serialization
        /// the mutex provides for real. A presentation of the CURRENT head rotates; a
        /// presentation of anything else is a replay: reuse detection, family revoked,
        /// session cookie deleted.
        /// </summary>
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
                    JarSessionCookie = null; // DeleteSessionCookie() on the rejected refresh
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
                    // Browser semantics: the cookie is attached from the jar at send
                    // time, BEFORE any earlier in-flight response updates the jar.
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
