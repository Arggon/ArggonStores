using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Auth;
using ArggonStores.Shared.Auth;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class AnonymousSurfaceRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<AnonymousSurfaceRateLimitTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";

    private readonly PostgreSqlDatabaseFixture<AnonymousSurfaceRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const int LoginPermitLimit = 2;
    private const int AntiforgeryPermitLimit = 6;

    private const int SessionRefreshPermitLimit = 2;

    public AnonymousSurfaceRateLimitTests(PostgreSqlDatabaseFixture<AnonymousSurfaceRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Login:PermitLimit"] = LoginPermitLimit.ToString(),
                        ["RateLimiting:Login:WindowSeconds"] = "30",
                        ["RateLimiting:SessionRefresh:PermitLimit"] = SessionRefreshPermitLimit.ToString(),
                        ["RateLimiting:SessionRefresh:WindowSeconds"] = "60",
                        ["RateLimiting:Antiforgery:PermitLimit"] = AntiforgeryPermitLimit.ToString(),
                        ["RateLimiting:Antiforgery:WindowSeconds"] = "60",
                        ["RateLimiting:PublicRead:PermitLimit"] = AntiforgeryPermitLimit.ToString(),
                        ["RateLimiting:PublicRead:WindowSeconds"] = "60",
                        ["MercadoPagoApplication:OAuthFailureRedirectUri"] = "http://localhost:8080/oauth/failure",
                        ["MercadoPagoApplication:OAuthSuccessRedirectUri"] = "http://localhost:8080/oauth/success",
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await _fixture.ResetDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task AntiforgeryToken_RateLimit_Returns429()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= AntiforgeryPermitLimit; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
            request.Headers.Add("X-Forwarded-For", "203.0.113.110");
            var response = await _client.SendAsync(request);

            if (i < AntiforgeryPermitLimit)
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            else
                limited = response;
        }

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"), "429 response must include Retry-After header");
    }

    [Fact]
    public async Task AntiforgeryToken_NormalUsage_StaysWellUnderLimit_AndNoStoreHeader()
    {
        for (var i = 0; i < 3; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
            request.Headers.Add("X-Forwarded-For", "203.0.113.111");
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.TryGetValues("Cache-Control", out var cacheControl),
                "antiforgery token response must set Cache-Control");
            Assert.Contains("no-store", cacheControl!.First());
        }
    }

    [Fact]
    public async Task AuthRefresh_RateLimit_Returns429()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= SessionRefreshPermitLimit; i++)
            limited = await PostJsonAsync("/api/auth/refresh", new RefreshRequest { RefreshToken = "invalid-token" }, "203.0.113.112");

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task AuthLogout_RateLimit_Returns429()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= LoginPermitLimit; i++)
            limited = await PostJsonAsync("/api/auth/logout", new LogoutRequest { RefreshToken = "invalid-token" }, "203.0.113.113");

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task CustomerRefresh_RateLimit_Returns429()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= SessionRefreshPermitLimit; i++)
        {
            limited = await SendWithAntiforgeryAsync("/api/account/refresh", new CustomerRefreshRequest { RefreshToken = "invalid-token" }, "203.0.113.114");
        }

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task CustomerRefresh_NormalUsage_PassesWellUnderLimit()
    {
        for (var i = 0; i < SessionRefreshPermitLimit; i++)
        {
            var response = await SendWithAntiforgeryAsync("/api/account/refresh", new CustomerRefreshRequest { RefreshToken = $"invalid-{i}" }, "203.0.113.115");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task LoginAfterRefreshBudgetExhausted_IsStillProcessed()
    {
        const string ip = "203.0.113.116";
        for (var i = 0; i <= SessionRefreshPermitLimit; i++)
        {
            var refresh = await SendWithAntiforgeryAsync("/api/account/refresh", new CustomerRefreshRequest { RefreshToken = "invalid-token" }, ip);
            if (i == SessionRefreshPermitLimit)
                Assert.Equal(HttpStatusCode.TooManyRequests, refresh.StatusCode);
        }

        var login = await SendWithAntiforgeryAsync(
            "/api/account/login",
            new CustomerLoginRequest { Email = "nobody@test.com", Password = "WrongPassw0rd1!" },
            ip);

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task RefreshAfterLoginBudgetExhausted_IsStillProcessed()
    {
        const string ip = "203.0.113.117";
        for (var i = 0; i <= LoginPermitLimit; i++)
        {
            var login = await SendWithAntiforgeryAsync(
                "/api/account/login",
                new CustomerLoginRequest { Email = "nobody@test.com", Password = "WrongPassw0rd1!" },
                ip);
            if (i == LoginPermitLimit)
                Assert.Equal(HttpStatusCode.TooManyRequests, login.StatusCode);
        }

        var refresh = await SendWithAntiforgeryAsync("/api/account/refresh", new CustomerRefreshRequest { RefreshToken = "invalid-token" }, ip);

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task MercadoPagoOAuthCallback_RateLimit_Returns429()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= AntiforgeryPermitLimit; i++)
        {
            var response = await _client.GetAsync("/api/stores/settings/mercadopago/oauth/callback?state=not-a-guid");
            if (i < AntiforgeryPermitLimit)
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            else
                limited = response;
        }

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
    }

    [Fact]
    public async Task FeaturesConfig_RateLimit_Returns429()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i <= AntiforgeryPermitLimit; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/config/features");
            request.Headers.Add("X-Forwarded-For", "203.0.113.118");
            var response = await _client.SendAsync(request);

            if (i < AntiforgeryPermitLimit)
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            else
                limited = response;
        }

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    private async Task<HttpResponseMessage> PostJsonAsync<T>(string url, T payload, string? clientIp = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        if (clientIp != null)
            request.Headers.Add("X-Forwarded-For", clientIp);
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendWithAntiforgeryAsync(string url, object payload, string clientIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("X-Forwarded-For", clientIp);
        request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync(clientIp));
        return await _client.SendAsync(request);
    }

    private async Task<string> GetAntiforgeryTokenAsync(string? clientIp = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        if (clientIp != null)
            request.Headers.Add("X-Forwarded-For", clientIp);
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();
        Assert.NotNull(body);
        return body!.Token;
    }
}
