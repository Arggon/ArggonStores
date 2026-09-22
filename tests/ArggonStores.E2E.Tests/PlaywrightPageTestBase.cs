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

    private readonly E2EAppHostFixture _fixture;
    private bool _sessionSeeded;

    protected PlaywrightPageTestBase(E2EAppHostFixture fixture) => _fixture = fixture;

    protected E2EAppHostFixture Fixture => _fixture;

    protected string PosBaseUrl => _fixture.PosBaseUrl;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync().ConfigureAwait(false);
        await Context.Tracing.StartAsync(new()
        {
            Screenshots = true,
            Snapshots = true,
            Sources = true,
        });
    }

    public override async Task DisposeAsync()
    {
        await Context.Tracing.StopAsync(new()
        {
            Path = Path.Combine(
                Environment.CurrentDirectory,
                "playwright-traces",
                $"trace-{WithTestNameAttribute.CurrentClassName}.{WithTestNameAttribute.CurrentTestName}.zip"),
        });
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
                Timeout = (float)E2EAppHostFixture.DefaultTimeout.TotalMilliseconds,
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

        await Page.GotoAsync(PosBaseUrl);
        await WaitForBlazorInteractiveAsync();
        await Page.WaitForSelectorAsync("#pos-cart", new()
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)E2EAppHostFixture.DefaultTimeout.TotalMilliseconds,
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
        if (currentResponse.IsSuccessStatusCode)
        {
            return;
        }

        if (currentResponse.StatusCode != System.Net.HttpStatusCode.NotFound)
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

    // POST /api/auth/login with the seeded admin credentials. The login endpoint is rate limited
    // (10 attempts / 15 min per client IP); in the test/dev environment loopback is a trusted
    // proxy, so each test sends its own 10.0.0.x X-Forwarded-For header to get its own bucket.
    // The 429 Retry-After fallback keeps the flow reliable even if the buckets ever share an IP.
    private async Task<LoginResponseDto> LoginViaApiAsync()
    {
        var forwardedFor = $"10.0.0.{Random.Shared.Next(2, 255)}";
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { username = "admin", password = "admin123" }),
            };
            request.Headers.Add("X-Forwarded-For", forwardedFor);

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

