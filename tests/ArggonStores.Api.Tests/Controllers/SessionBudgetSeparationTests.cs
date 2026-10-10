using System.Net;
using System.Net.Http.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Session bootstrap vs credential budgets (bug-storefront-session-budgets-lockout):
/// every storefront hard load fetches an antiforgery token and exchanges its refresh
/// cookie, so those endpoints have their own budgets and normal browsing must never lock
/// a shopper out of signing in. Unlike the rate-limit suites (which shrink the windows
/// to trip them cheaply), this class runs the real default budgets and only tightens the
/// Login window to one attempt — so a login that gets processed proves the browsing
/// above did not spend it.
/// </summary>
public class SessionBudgetSeparationTests : IClassFixture<PostgreSqlDatabaseFixture<SessionBudgetSeparationTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";

    private readonly PostgreSqlDatabaseFixture<SessionBudgetSeparationTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    public SessionBudgetSeparationTests(PostgreSqlDatabaseFixture<SessionBudgetSeparationTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        // Exactly one credential attempt is allowed: if the browsing
                        // below had drained the Login window, the login would answer 429
                        // instead of 401 (the pre-fix behavior).
                        ["RateLimiting:Login:PermitLimit"] = "1",
                        ["RateLimiting:Login:WindowSeconds"] = "60",
                        // tests run over plain HTTP; see AccountControllerTests
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task ElevenHardLoads_ThenLogin_IsStillProcessed()
    {
        // The exact repro from the bug report: each storefront hard load = one
        // antiforgery token + one refresh. Pre-fix, the 11th antiforgery fetch answered
        // 429 (10/60s budget) and the login answered 429 (Login window drained by the
        // refreshes, 10/15 min in Development).
        const string ip = "203.0.113.130";

        for (var i = 0; i < 11; i++)
        {
            var (antiforgery, token) = await GetAntiforgeryAsync(ip);
            Assert.Equal(HttpStatusCode.OK, antiforgery.StatusCode);

            var refresh = await PostWithAntiforgeryAsync("/api/account/refresh", new CustomerRefreshRequest(), ip, token);
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode); // guest: no session cookie
        }

        var (loginAntiforgery, loginToken) = await GetAntiforgeryAsync(ip);
        Assert.Equal(HttpStatusCode.OK, loginAntiforgery.StatusCode);

        var login = await PostWithAntiforgeryAsync(
            "/api/account/login",
            new CustomerLoginRequest { Email = "nobody@test.com", Password = "WrongPassw0rd1!" },
            ip,
            loginToken);

        // Processed by the endpoint (invalid credentials), not rejected by the limiter.
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task ExhaustedLoginWindow_DoesNotBlockTheSessionBootstrap()
    {
        // Reverse direction: a shopper who mistyped their password (window now closed)
        // can still reload the storefront without the refresh being rejected.
        const string ip = "203.0.113.131";

        var (_, firstToken) = await GetAntiforgeryAsync(ip);
        var firstLogin = await PostWithAntiforgeryAsync(
            "/api/account/login",
            new CustomerLoginRequest { Email = "nobody@test.com", Password = "WrongPassw0rd1!" },
            ip,
            firstToken);
        Assert.Equal(HttpStatusCode.Unauthorized, firstLogin.StatusCode);

        var (_, secondToken) = await GetAntiforgeryAsync(ip);
        var secondLogin = await PostWithAntiforgeryAsync(
            "/api/account/login",
            new CustomerLoginRequest { Email = "nobody@test.com", Password = "WrongPassw0rd1!" },
            ip,
            secondToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, secondLogin.StatusCode);

        var (antiforgery, refreshToken) = await GetAntiforgeryAsync(ip);
        Assert.Equal(HttpStatusCode.OK, antiforgery.StatusCode);
        var refresh = await PostWithAntiforgeryAsync("/api/account/refresh", new CustomerRefreshRequest(), ip, refreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task DefaultAntiforgeryBudget_AllowsRepeatedHardLoadBootstraps()
    {
        // Pins the raised budget (> 10, the pre-fix limit): twelve consecutive
        // bootstraps from one IP all receive a token.
        const string ip = "203.0.113.132";

        for (var i = 0; i < 12; i++)
        {
            var (response, _) = await GetAntiforgeryAsync(ip);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private async Task<(HttpResponseMessage Response, string Token)> GetAntiforgeryAsync(string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        request.Headers.Add("X-Forwarded-For", ip);
        var response = await _client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            return (response, string.Empty);

        var body = await response.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();
        return (response, body?.Token ?? string.Empty);
    }

    private async Task<HttpResponseMessage> PostWithAntiforgeryAsync(string url, object payload, string ip, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("X-Forwarded-For", ip);
        request.Headers.Add(AntiforgeryHeader, token);
        return await _client.SendAsync(request);
    }
}
