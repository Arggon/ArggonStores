using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Rate limiting on the customer password-reset endpoints (security H1): both
/// password-reset/request and password-reset/confirm share the LoginPolicy fixed
/// window, so brute-forcing tokens or emails is bounded per client IP.
/// </summary>
public class PasswordResetRateLimitTests : IClassFixture<PostgreSqlDatabaseFixture<PasswordResetRateLimitTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";

    private readonly PostgreSqlDatabaseFixture<PasswordResetRateLimitTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    public PasswordResetRateLimitTests(PostgreSqlDatabaseFixture<PasswordResetRateLimitTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Login:PermitLimit"] = "2",
                        ["RateLimiting:Login:WindowSeconds"] = "30",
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
    public async Task PasswordResetRequest_RateLimit_Returns429WithRetryAfter()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i < 3; i++)
            limited = await PostResetRequestAsync();

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"), "429 response must include Retry-After header");

        var body = await limited.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
        Assert.NotNull(body);
        Assert.True(body!.ContainsKey("retryAfter"), "429 response must include retryAfter field");
    }

    [Fact]
    public async Task PasswordResetConfirm_RateLimit_Returns429WithRetryAfter()
    {
        HttpResponseMessage? limited = null;

        for (var i = 0; i < 3; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/password-reset/confirm")
            {
                Content = JsonContent.Create(new CustomerPasswordResetConfirmRequest
                {
                    Email = $"nobody_{Guid.NewGuid():N}@test.com",
                    Token = "any-token",
                    NewPassword = "NewPassw0rd3!"
                })
            };
            request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync());
            limited = await _client.SendAsync(request);
        }

        Assert.NotNull(limited);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited!.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"), "429 response must include Retry-After header");
    }

    private async Task<HttpResponseMessage> PostResetRequestAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/password-reset/request")
        {
            Content = JsonContent.Create(new CustomerPasswordResetRequestRequest
            {
                Email = $"nobody_{Guid.NewGuid():N}@test.com"
            })
        };
        request.Headers.Add(AntiforgeryHeader, await GetAntiforgeryTokenAsync());
        return await _client.SendAsync(request);
    }

    private async Task<string> GetAntiforgeryTokenAsync()
    {
        var response = await _client.GetAsync("/api/account/antiforgery/token");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();
        Assert.NotNull(body);
        return body!.Token;
    }
}
