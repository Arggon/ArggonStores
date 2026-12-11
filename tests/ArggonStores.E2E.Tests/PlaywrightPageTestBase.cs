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
        var browser = Environment.GetEnvironmentVariable("BROWSER");
        if (!string.IsNullOrEmpty(browser)
            && browser is not ("chromium" or "firefox" or "webkit"))
        {
            Environment.SetEnvironmentVariable("BROWSER", "chromium");
        }
    }

    private static int _nextPartitionOctet;

    private readonly E2EAppHostFixture _fixture;
    private bool _sessionSeeded;

    private static readonly bool TracingEnabled = IsTruthy(Environment.GetEnvironmentVariable("E2E_TRACE"));
    private bool _tracingStarted;

    private static bool IsTruthy(string? value) =>
        value is not null
        && (value.Equals("1", StringComparison.OrdinalIgnoreCase)
            || value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase));

    private string _rateLimitPartitionIp = string.Empty;

    protected PlaywrightPageTestBase(E2EAppHostFixture fixture) => _fixture = fixture;

    protected E2EAppHostFixture Fixture => _fixture;

    protected string PosBaseUrl => _fixture.PosBaseUrl;

    protected string RateLimitPartitionIp => _rateLimitPartitionIp;

    private static string NextRateLimitPartitionIp()
    {
        var octet = ((Interlocked.Increment(ref _nextPartitionOctet) - 1) % 254) + 1;
        return $"10.0.0.{octet}";
    }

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

        await Context.RouteAsync("**/api/**", route =>
        {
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

    protected async Task WaitForBlazorInteractiveAsync()
    {
        await Page.WaitForSelectorAsync(
            "#loading-screen",
            new()
            {
                State = WaitForSelectorState.Detached,
                Timeout = (float)E2EAppHostFixture.StartupTimeout.TotalMilliseconds,
            });
    }

    protected async Task ConfigureApiBaseUrlAsync()
    {
        var apiBaseUrl = Fixture.ApiClient.BaseAddress!.ToString();
        await Page.RouteAsync("**/appsettings.Development.json", route => route.FulfillAsync(new()
        {
            ContentType = "application/json",
            Body = JsonSerializer.Serialize(new { ApiBaseUrl = apiBaseUrl }),
        }));
    }

    protected async Task SignInViaApiAsync()
    {
        await SeedSessionViaApiAsync();

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/pos");
        await WaitForBlazorInteractiveAsync();
        await Page.WaitForSelectorAsync("#pos-cart", new()
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds,
        });
    }

    protected async Task HardLoadAuthenticatedPageAsync(string path)
    {
        await SeedSessionViaApiAsync();

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + path);
        await WaitForBlazorInteractiveAsync();
    }


    protected async Task ArmRouteAbortAsync(string urlPattern) =>
        await Page.RouteAsync(urlPattern, route => route.AbortAsync());

    protected async Task DisarmRouteAbortAsync(string urlPattern) =>
        await Page.UnrouteAsync(urlPattern);

    protected async Task<string?> ReadDataTransferConsentVersionAsync()
    {
        using var response = await Fixture.ApiClient.GetAsync("/api/config/features").ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync().ConfigureAwait(false));
        return document.RootElement.TryGetProperty("internationalTransferConsent", out var consent)
               && consent.TryGetProperty("enabled", out var enabled)
               && enabled.ValueKind == JsonValueKind.True
               && consent.TryGetProperty("textVersion", out var version)
            ? version.GetString()
            : null;
    }

    protected async Task AcceptDataTransferConsentAsync() =>
        await Page.GetByTestId("data-transfer-consent").CheckAsync().ConfigureAwait(false);

    protected async Task ReloadToFreshQueryStateAsync()
    {
        await Page.ReloadAsync();
        await WaitForBlazorInteractiveAsync();
    }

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

        _ = errorTask.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
        await dataTask.ConfigureAwait(false);
    }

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

    private async Task EnsureOpenShiftViaApiAsync(string accessToken)
    {
        using var current = new HttpRequestMessage(HttpMethod.Get, "/api/cash/current-shift");
        current.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var currentResponse = await Fixture.ApiClient.SendAsync(current);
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

