using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Xunit.Sdk;

namespace ArggonStores.E2E.Tests;

[WithTestName]
[Collection("E2E")]
public abstract class PlaywrightPageTestBase : PageTest
{
    static PlaywrightPageTestBase()
    {
        // The desktop session sets BROWSER=omarchy-launch-browser, which the Playwright.Xunit
        // adapter rejects; fall back to chromium unless a supported browser was explicitly chosen.
        var browser = Environment.GetEnvironmentVariable("BROWSER");
        if (!string.IsNullOrEmpty(browser)
            && browser is not ("chromium" or "firefox" or "webkit"))
        {
            Environment.SetEnvironmentVariable("BROWSER", "chromium");
        }
    }

    // The whole suite shares one API and every browser request leaves from the loopback
    // address, so without a per-test partition the browser calls to the Login policy
    // (/api/auth/login|logout, /api/account/login|logout; 10 attempts / 15 min in
    // Development) draw from ONE fixed window: the anonymous storefront tests spend it
    // before the manager block signs in, whose logins then answer 429 Retry-After: 900
    // (bug-e2e-suite-exhausts-login-rate-limit-budget). Refresh traffic now bills the
    // SessionRefreshPolicy instead (bug-storefront-session-budgets-lockout), but the
    // partition below still isolates both budgets.
    // Each test therefore claims its own partition: the API's ForwardedHeaders
    // configuration trusts loopback as a proxy in Development/Testing, so the
    // X-Forwarded-For address below (applied by the context route to every /api/**
    // request the browser makes, and by LoginViaApiAsync to the fixture's own API
    // logins) resolves this test to a private 10.0.0.x bucket. The 15-minute window
    // outlives the suite, so the address must be unique per test — re-randomizing it
    // per request would just move the exhaustion around.
    private static int _nextPartitionOctet;

    private readonly E2EAppHostFixture _fixture;
    private bool _sessionSeeded;

    // Tracing (screenshots/snapshots/sources per action) is expensive: it must not slow
    // down the normal green CI run. CI runs the first attempt with E2E_TRACE=0 and only
    // the automatic retry after a failure exports E2E_TRACE=1 (scripts/ci/e2e-trace-mode.sh),
    // so a failing re-run still saves traces; a local run can opt in with
    // `E2E_TRACE=1 dotnet test tests/ArggonStores.E2E.Tests`
    // (task-e2e-record-playwright-traces-only-when-a-run-fails).
    private static readonly bool TracingEnabled = IsTruthy(Environment.GetEnvironmentVariable("E2E_TRACE"));
    private bool _tracingStarted;

    private static bool IsTruthy(string? value) =>
        value is not null
        && (value.Equals("1", StringComparison.OrdinalIgnoreCase)
            || value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase));

    // This test's Login rate-limit partition (assigned in InitializeAsync). 10.0.0.0/8
    // never routes anywhere here: it only exists for the trusted loopback proxy to
    // resolve to, and the suite has far fewer tests than the 254 addresses available.
    private string _rateLimitPartitionIp = string.Empty;

    protected PlaywrightPageTestBase(E2EAppHostFixture fixture) => _fixture = fixture;

    protected E2EAppHostFixture Fixture => _fixture;

    protected string PosBaseUrl => _fixture.PosBaseUrl;

    // This test's private rate-limit partition (the X-Forwarded-For value the browser
    // route and LoginViaApiAsync send). Tests that call Fixture.ApiClient directly —
    // seeding carts/orders through the storefront API, for instance — must send it too:
    // those calls otherwise share the suite-wide loopback bucket, where the Order policy
    // (10 creations / 60s) is exhausted by a handful of theories (PR #843 e2e failure).
    protected string RateLimitPartitionIp => _rateLimitPartitionIp;

    private static string NextRateLimitPartitionIp()
    {
        var octet = ((Interlocked.Increment(ref _nextPartitionOctet) - 1) % 254) + 1;
        return $"10.0.0.{octet}";
    }

    // Fail fast when the API's database is gone (#806): once Postgres dies mid-run every
    // remaining test would otherwise burn its full assertion/login timeout against 500s
    // until the CI job times out. Each test probes /health/ready (includes PostgreSQL, #791);
    // after the first failed probe the rest of the run fails immediately with this message.
    private static string? _apiDatabaseDownReason;

    private async Task EnsureApiDatabaseUpAsync()
    {
        if (_apiDatabaseDownReason is not null)
        {
            throw new InvalidOperationException(_apiDatabaseDownReason);
        }

        string? failure;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await _fixture.ApiClient
                .GetAsync(new Uri("/health/ready", UriKind.Relative), cts.Token)
                .ConfigureAwait(false);
            failure = response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode}";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            failure = ex.GetType().Name;
        }

        if (failure is not null)
        {
            _apiDatabaseDownReason =
                $"E2E aborted: API /health/ready (PostgreSQL) failed ({failure}); " +
                "the database is down, so the remaining tests fail fast instead of timing out (#806).";
            throw new InvalidOperationException(_apiDatabaseDownReason);
        }
    }

    public override async Task InitializeAsync()
    {
        await EnsureApiDatabaseUpAsync().ConfigureAwait(false);
        await base.InitializeAsync().ConfigureAwait(false);

        _rateLimitPartitionIp = NextRateLimitPartitionIp();

        // Routing does not intercept WebSockets; the /hubs/orders negotiate + upgrade
        // are not behind the Login policy, so the SignalR connection needs nothing
        // here (and could not be routed anyway).
        await Context.RouteAsync("**/api/**", route =>
        {
            // Headers replaces the request's header set, so the originals are carried
            // over explicitly.
            var headers = new Dictionary<string, string>(route.Request.Headers)
            {
                ["X-Forwarded-For"] = _rateLimitPartitionIp,
            };
            return route.ContinueAsync(new() { Headers = headers });
        });

        if (TracingEnabled)
        {
            await Context.Tracing.StartAsync(new()
            {
                Screenshots = true,
                Snapshots = true,
                Sources = true,
            });
            _tracingStarted = true;
        }
    }

    public override async Task DisposeAsync()
    {
        if (_tracingStarted)
        {
            await Context.Tracing.StopAsync(new()
            {
                Path = Path.Combine(
                    Environment.CurrentDirectory,
                    "playwright-traces",
                    $"trace-{WithTestNameAttribute.CurrentClassName}.{WithTestNameAttribute.CurrentTestName}.zip"),
            });
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    // Standalone WASM (no prerendering): #app starts with only the static #loading-screen
    // until the .NET runtime boots and Blazor renders, replacing it. Waiting for that
    // element to detach is the WASM-only interactivity signal and is route/auth-independent
    // (an unauthenticated visit to "/" redirects to /login before the POS page can render).
    protected async Task WaitForBlazorInteractiveAsync()
    {
        await Page.WaitForSelectorAsync(
            "#loading-screen",
            new()
            {
                State = WaitForSelectorState.Detached,
                // WASM runtime boot is environment-bound (cold download in CI):
                // startup budget, not the assertion budget.
                Timeout = (float)E2EAppHostFixture.StartupTimeout.TotalMilliseconds,
            });
    }

    // The WASM app's static appsettings.Development.json hardcodes http://localhost:5000/,
    // which is dead in Aspire testing mode — serve the real API base URL to the browser.
    protected async Task ConfigureApiBaseUrlAsync()
    {
        var apiBaseUrl = Fixture.ApiClient.BaseAddress!.ToString();
        await Page.RouteAsync("**/appsettings.Development.json", route => route.FulfillAsync(new()
        {
            ContentType = "application/json",
            Body = JsonSerializer.Serialize(new { ApiBaseUrl = apiBaseUrl }),
        }));
    }

    // Logs in through the API (NOT the browser) and seeds the browser session by planting the
    // refresh token into localStorage BEFORE the app boots. On startup the app calls
    // POST /api/auth/refresh with pos_refresh_token to restore the session (AuthState), so that
    // single key is all that must be present — the access token is kept in-memory.
    protected async Task SignInViaApiAsync()
    {
        await SeedSessionViaApiAsync();

        // The POS moved from the root to /pos (task-root-opens-marketplace).
        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/pos");
        await WaitForBlazorInteractiveAsync();
        await Page.WaitForSelectorAsync("#pos-cart", new()
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds,
        });
    }

    // Hard-loads (full document load) an authenticated route by its app-root-relative path,
    // e.g. "/inventory/orders". Unlike SignInViaApiAsync this performs a single document load
    // of the requested route, so routes that never render the POS shell (manager pages reached
    // directly by URL) are not forced through the POS cart wait. The session seed is shared
    // with SignInViaApiAsync, so a test may sign in and then hard-load without logging in again.
    // Requires ConfigureApiBaseUrlAsync() first, like the sign-in helper.
    protected async Task HardLoadAuthenticatedPageAsync(string path)
    {
        await SeedSessionViaApiAsync();

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + path);
        await WaitForBlazorInteractiveAsync();
    }

    // ---- Failure-injection seam (task-e2e-failure-injection-seam) ----
    //
    // bUnit cannot make a Blazor page's backing HTTP call fail, and the QA bug
    // hunt (bug-misleading-failure-states and its follow-ups) lived exactly in
    // that seam: failure-copy surfaces whose honest error + retry states only
    // render when a load genuinely fails. These helpers inject a transport-level
    // failure into a running page through Playwright route interception and
    // restore the route afterwards, so a test can walk the real stack through
    // abort → failure copy → unblock → retry → recovery.
    //
    // Precedence contract: InitializeAsync already registered `**/api/**` (the
    // rate-limit partition ContinueAsync). Playwright runs the MOST RECENTLY
    // registered matching handler first, so a more specific abort pattern armed
    // here wins while armed; after DisarmRouteAbortAsync removes it, those
    // requests fall through to the base handler again and keep this test's
    // X-Forwarded-For partition. Always disarm through DisarmRouteAbortAsync —
    // never unrouting `**/api/**` yourself, which would strip the partition.

    // Aborts every request matching `urlPattern` (Playwright URL glob, e.g.
    // `**/api/dashboard/**`) with net::ERR_FAILED — what a browser sees when the
    // backend is unreachable. The WASM query cache swallows the exception and
    // retries with backoff (3 retries, 1s/2s/3s — QueryCacheService) before it
    // surfaces the exhausted fetch as an IsError result, so a failure copy may
    // take several seconds to render: assert with E2EAppHostFixture.AssertionTimeout.
    protected async Task ArmRouteAbortAsync(string urlPattern) =>
        await Page.RouteAsync(urlPattern, route => route.AbortAsync());

    // Restores a route armed by ArmRouteAbortAsync: removes the abort handler for
    // `urlPattern` so its requests reach the API again (through the base
    // `**/api/**` partition route). Safe to call while failed-attempt retries are
    // still in flight — only requests issued after this returns pass through.
    protected async Task DisarmRouteAbortAsync(string urlPattern) =>
        await Page.UnrouteAsync(urlPattern);

    // Hard document reload of the current page. The WASM runtime restarts, so the
    // app's in-memory QueryCacheService starts empty and the next render must
    // really fetch — this is the reliable way to re-run a load under a route
    // abort, where a soft in-app navigation could serve stale-while-revalidate
    // cache state and never hit the armed abort.
    protected async Task ReloadToFreshQueryStateAsync()
    {
        await Page.ReloadAsync();
        await WaitForBlazorInteractiveAsync();
    }

    // Waits until `expected` becomes visible, but fails FAST with a diagnostic when
    // the page renders one of its honest failure states (`errorTestIds`) first.
    // Without this race, a data-dependent load failure leaves the expected element
    // permanently absent and the plain ToBeVisibleAsync burns its WHOLE timeout —
    // 300 s on CI — before reporting a bare "element(s) not found" whose aria
    // snapshot buries the real signal ("Error de carga" + "Reintentar"; CI runs
    // 38087962180 / 38090532182, EnterOnFocusedSalesHistory{Row,MobileCard}).
    // The first state to appear decides: the error branch throws naming the
    // rendered failure testid, the data branch returns, and a wait where neither
    // state ever appears still surfaces the original timeout through the data task.
    protected async Task ExpectVisibleOrFailFastOnErrorStateAsync(ILocator expected, params string[] errorTestIds)
    {
        var selector = string.Join(", ", errorTestIds.Select(id => $"[data-testid=\"{id}\"]"));
        var errorState = Page.Locator(selector);
        var options = new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds,
        };

        var dataTask = expected.WaitForAsync(options);
        var errorTask = errorState.WaitForAsync(options);
        var winner = await Task.WhenAny(dataTask, errorTask).ConfigureAwait(false);

        if (winner == errorTask && errorTask.IsCompletedSuccessfully)
        {
            // Observe the losing data wait so its later timeout never surfaces as
            // an unobserved task exception after this test has already failed.
            _ = dataTask.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);

            var rendered = new List<string>();
            foreach (var id in errorTestIds)
            {
                if (await Page.Locator($"[data-testid=\"{id}\"]").CountAsync().ConfigureAwait(false) > 0)
                {
                    rendered.Add(id);
                }
            }

            throw new InvalidOperationException(
                $"The page rendered its honest failure state ({string.Join(" | ", rendered)}) " +
                $"instead of the expected element ({selector}); failing fast instead of burning the " +
                $"{E2EAppHostFixture.AssertionTimeout.TotalSeconds:0}s timeout. Page: {Page.Url}");
        }

        // The data locator won (success — awaited below) or the error wait itself
        // timed out first (neither state rendered — surface the data wait's own
        // timeout, the same failure the plain assertion would have produced). Either
        // way the losing task must be observed to keep unobserved-exception noise
        // out of the run.
        _ = errorTask.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
        await dataTask.ConfigureAwait(false);
    }

    // Waits until ANY of the given data-testids is visible and returns the union
    // locator, so the same locator can be asserted hidden after recovery. Needed
    // because the failure-copy surfaces split their error rendering into
    // path-dependent branches (exception → e.g. dashboard-load-error, exhausted
    // query-cache fetch → dashboard-load-failed) that share one retry testid.
    protected async Task<ILocator> ExpectAnyTestidVisibleAsync(params string[] testIds)
    {
        var selector = string.Join(", ", testIds.Select(id => $"[data-testid=\"{id}\"]"));
        var failureState = Page.Locator(selector);
        await Expect(failureState).ToBeVisibleAsync(new()
        {
            Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds,
        });
        return failureState;
    }

    // One API login + open shift + refresh-token seed per browser context. The seed script is
    // guarded because the app single-uses (rotates) the refresh token on every successful
    // refresh and persists the replacement to localStorage (AuthState.InitializeAsync ->
    // PersistRefreshTokenAsync): re-planting the API-login token on every document load would
    // replay a token the server already consumed, the refresh would answer 401 and the app
    // would clear the session and fall back to /login. Seeding only while the key is absent
    // gives the first document the login token and leaves every later document — including a
    // hard load after SignInViaApiAsync — on the app's own rotated token.
    private async Task SeedSessionViaApiAsync()
    {
        if (_sessionSeeded)
        {
            return;
        }

        var login = await LoginViaApiAsync();
        await EnsureOpenShiftViaApiAsync(login.AccessToken);
        await Context.AddInitScriptAsync(
            $$"""
            if (!localStorage.getItem('pos_refresh_token')) {
                localStorage.setItem('pos_refresh_token', {{JsonSerializer.Serialize(login.RefreshToken)}});
            }
            """);

        _sessionSeeded = true;
    }

    // Checkout renders the POS cart only while a cash shift is open: with no open shift the
    // page shows the onboarding overlay instead (shift UI redesign #255), so on a fresh
    // database — CI, or a new AppHost data volume — #pos-cart never renders and the wait
    // above would time out. Open the shift through the API before the browser visit.
    private async Task EnsureOpenShiftViaApiAsync(string accessToken)
    {
        using var current = new HttpRequestMessage(HttpMethod.Get, "/api/cash/current-shift");
        current.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var currentResponse = await Fixture.ApiClient.SendAsync(current);
        // issue #693: the API answers 204 No Content when no shift is open
        // (404 accepted too, for an older API build).
        var noOpenShift = currentResponse.StatusCode is System.Net.HttpStatusCode.NoContent
            or System.Net.HttpStatusCode.NotFound;
        if (currentResponse.IsSuccessStatusCode && !noOpenShift)
        {
            return;
        }

        if (!noOpenShift)
        {
            var currentBody = await currentResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"GET /api/cash/current-shift failed with {(int)currentResponse.StatusCode}: {currentBody}");
        }

        using var open = new HttpRequestMessage(HttpMethod.Post, "/api/cash/start-shift")
        {
            Content = JsonContent.Create(new { openingBalance = 0m }),
        };
        open.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var openResponse = await Fixture.ApiClient.SendAsync(open);
        if (!openResponse.IsSuccessStatusCode)
        {
            var openBody = await openResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"POST /api/cash/start-shift failed with {(int)openResponse.StatusCode}: {openBody}");
        }
    }

    // POST /api/auth/login with the seeded admin credentials. The login endpoint is
    // rate limited (Login policy: 10 attempts / 15 min per client IP); the request
    // sends this test's private X-Forwarded-For partition — the same one the browser
    // route uses, so the fixture's API logins and the browser share this test's bucket
    // and no other test's. The 429 Retry-After fallback keeps the flow reliable even
    // if a partition is ever shared.
    private async Task<LoginResponseDto> LoginViaApiAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { username = "admin", password = "admin123" }),
            };
            request.Headers.Add("X-Forwarded-For", _rateLimitPartitionIp);

            using var response = await Fixture.ApiClient.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                var login = await response.Content.ReadFromJsonAsync<LoginResponseDto>();
                if (login is null || string.IsNullOrEmpty(login.RefreshToken))
                {
                    throw new InvalidOperationException(
                        "API login succeeded but the response did not include a refresh token.");
                }

                return login;
            }

            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < 5)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)
                    ?? TimeSpan.FromSeconds(15);
                await Task.Delay(retryAfter);
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"API login failed with {(int)response.StatusCode} ({response.StatusCode}): {body}");
        }
    }

    private sealed record LoginResponseDto(string AccessToken, string RefreshToken);
}

internal sealed class WithTestNameAttribute : BeforeAfterTestAttribute
{
    public static string CurrentTestName { get; private set; } = string.Empty;
    public static string CurrentClassName { get; private set; } = string.Empty;

    public override void Before(MethodInfo methodInfo)
    {
        CurrentTestName = methodInfo.Name;
        CurrentClassName = methodInfo.DeclaringType!.Name;
    }
}

