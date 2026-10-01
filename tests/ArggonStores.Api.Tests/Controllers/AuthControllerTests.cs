using System.Net;
using ArggonStores.Shared.Auth;
using ArggonStores.Application.Auth;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Controllers;

public class AuthControllerTests : IClassFixture<PostgreSqlDatabaseFixture<AuthControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<AuthControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestUsername = "testcashier";
    private const string TestPassword = "TestPass123!";

    public AuthControllerTests(PostgreSqlDatabaseFixture<AuthControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Login:PermitLimit"] = "3",
                        ["RateLimiting:Login:WindowMinutes"] = "1"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        if (!await context.Users.AnyAsync(u => u.Username == TestUsername))
        {
            context.Users.Add(new User
            {
                Id = Guid.NewGuid(),
                Username = TestUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(TestPassword),
                FullName = "Test Cashier",
                Role = UserRole.Cashier,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Login_WithValidCredentials_Returns200AndToken()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(result);
        Assert.NotEmpty(result.AccessToken);
        Assert.NotNull(result.User);
        Assert.Equal(TestUsername, result.User.Username);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = "WrongPassword!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithNonExistentUser_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "nobody_exists",
            Password = "SomePassword!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_ValidCredentials_TokenIsValidJwtFormat()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(result);
        Assert.NotEmpty(result.AccessToken);

        // Decode JWT payload (base64) and verify it's a proper JWT (3 parts)
        var parts = result.AccessToken.Split('.');
        Assert.Equal(3, parts.Length); // header.payload.signature

        var payload = parts[1];
        // Pad base64 string
        var paddedPayload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        var decodedPayload = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(paddedPayload));
        Assert.Contains(TestUsername, decodedPayload);
    }

    [Fact]
    public async Task Refresh_WithValidToken_ReturnsNewTokenPair()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        var oldRefreshToken = login.RefreshToken;

        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = oldRefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        var result = await refreshResponse.Content.ReadFromJsonAsync<RefreshResponse>();
        Assert.NotNull(result);
        Assert.NotEmpty(result.AccessToken);
        Assert.NotEmpty(result.RefreshToken);
        Assert.NotEqual(oldRefreshToken, result.RefreshToken);
    }

    [Fact]
    public async Task Refresh_WithExpiredToken_Returns401()
    {
        var rawToken = "expired-test-token-for-testing-purposes";
        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var user = await context.Users.FirstAsync(u => u.Username == TestUsername);

        context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(-1),
            CreatedAt = DateTime.UtcNow.AddDays(-2)
        });
        await context.SaveChangesAsync();

        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = rawToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithRevokedToken_Returns401()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);

        var logoutResponse = await _client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest
        {
            RefreshToken = login.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, logoutResponse.StatusCode);

        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = login.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, refreshResponse.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithReusedToken_DetectsTheft()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        var oldRefreshToken = login.RefreshToken;

        var firstRefresh = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = oldRefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);

        var reuseResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = oldRefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, reuseResponse.StatusCode);
    }

    [Fact]
    public async Task Logout_WithValidToken_Returns200()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);

        var logoutResponse = await _client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest
        {
            RefreshToken = login.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, logoutResponse.StatusCode);
    }

    [Fact]
    public async Task Logout_WithStaleRotatedToken_Returns200AndSuccessorHeadRemainsUsable()
    {
        // Row-scoped logout contract (spec-refresh-tokens-089, "revoke the matching
        // row"): logout with a stale (already rotated) head revokes exactly that row
        // and leaves the live successor head alive — no family wipe on logout. This
        // is why the client must resolve the CURRENT head under its refresh lock at
        // logout (bug-logout-revokes-a-stale-persisted-refresh-head); changing this
        // behavior requires a deliberate spec update.
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = TestUsername,
            Password = TestPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        var staleToken = login.RefreshToken;

        var firstRefresh = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = staleToken
        });
        Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);
        var rotated = await firstRefresh.Content.ReadFromJsonAsync<RefreshResponse>();
        Assert.NotNull(rotated);

        var logoutResponse = await _client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest
        {
            RefreshToken = staleToken
        });
        Assert.Equal(HttpStatusCode.OK, logoutResponse.StatusCode);

        var successorRefresh = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = rotated.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, successorRefresh.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithoutToken_Returns400WithModelStateError()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = ""
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("refreshToken", out _), "ModelState errors must mention the RefreshToken field");
    }

    [Fact]
    public async Task Refresh_WithWhitespaceToken_Returns400WithModelStateError()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = "   "
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("refreshToken", out _), "ModelState errors must mention the RefreshToken field");
    }

    [Fact]
    public async Task Logout_WithoutToken_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest
        {
            RefreshToken = ""
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }


    // task-issue-9: refresh/logout share the LoginPolicy partition, so the
    // counting tests below use a dedicated client IP to stay isolated from
    // the other tests in this class.
    private async Task<HttpResponseMessage> PostAsLoginPolicyTestAsync<T>(string url, T payload, string clientIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("X-Forwarded-For", clientIp);
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task Login_RateLimit_Returns429()
    {
        using var scope = _factory.Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int>("RateLimiting:Login:PermitLimit");
        var windowMinutes = config.GetValue<int>("RateLimiting:Login:WindowMinutes");

        int attempts = permitLimit + 2;
        for (int i = 0; i < attempts; i++)
        {
            var response = await PostAsLoginPolicyTestAsync("/api/auth/login", new LoginRequest
            {
                Username = "nonexistent",
                Password = "wrong"
            }, "203.0.113.101");

            if (i < permitLimit)
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            else
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [Fact]
    public async Task Login_RateLimit_SharedWithLogout_ButNotWithSessionRefresh()
    {
        // bug-storefront-session-budgets-lockout: the session bootstrap
        // (/api/auth/refresh) moved to its own SessionRefreshPolicy so POS hard loads
        // cannot drain the credential window; logout is a credential action and keeps
        // sharing the LoginPolicy per-IP partition.
        using var scope = _factory.Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int>("RateLimiting:Login:PermitLimit");

        for (int i = 0; i < permitLimit + 5; i++)
        {
            var response = await PostAsLoginPolicyTestAsync("/api/auth/login", new LoginRequest
            {
                Username = "nonexistent",
                Password = "wrong"
            }, "203.0.113.102");

            if (i >= permitLimit)
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
                Assert.True(response.Headers.Contains("Retry-After"));
            }
        }

        // The session bootstrap is not on the LoginPolicy partition: an empty refresh
        // token is a validation failure (400), never a 429.
        var refresh = await PostAsLoginPolicyTestAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = ""
        }, "203.0.113.102");
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);

        // Logout still shares the LoginPolicy partition.
        var logout = await PostAsLoginPolicyTestAsync("/api/auth/logout", new LogoutRequest
        {
            RefreshToken = ""
        }, "203.0.113.102");
        Assert.Equal(HttpStatusCode.TooManyRequests, logout.StatusCode);
    }

    [Fact]
    public async Task Login_RateLimit_ReadsCorrectConfigValues()
    {
        using var scope = _factory.Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        var permitLimit = config.GetValue<int>("RateLimiting:Login:PermitLimit");
        var windowMinutes = config.GetValue<int>("RateLimiting:Login:WindowMinutes");

        Assert.Equal(3, permitLimit);
        Assert.Equal(1, windowMinutes);
    }

    [Fact]
    public async Task Login_RateLimit_AppliesToSuccessfulLogins()
    {
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        var username = $"ratelimit_user_{uniqueId}";
        var password = "TestPass123!";

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            context.Users.Add(new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                FullName = "Rate Limit Test User",
                Role = UserRole.Cashier,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        for (int i = 0; i < 5; i++)
        {
            var response = await PostAsLoginPolicyTestAsync("/api/auth/login", new LoginRequest
            {
                Username = username,
                Password = password
            }, "203.0.113.103");

            if (i < 3)
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            else
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [Fact]
    public async Task Login_RateLimit_429Response_IncludesRetryAfter()
    {
        using var scope = _factory.Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int>("RateLimiting:Login:PermitLimit");

        for (int i = 0; i < permitLimit + 1; i++)
        {
            var response = await PostAsLoginPolicyTestAsync("/api/auth/login", new LoginRequest
            {
                Username = "nonexistent",
                Password = "wrong"
            }, "203.0.113.104");

            if (i < permitLimit)
                continue;

            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);

            var body = await response.Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
            Assert.NotNull(body);
            Assert.True(body.ContainsKey("retryAfter"), "429 response must include retryAfter field");
            Assert.True(body["retryAfter"].ValueKind == JsonValueKind.Number, "retryAfter must be a number");

            Assert.True(response.Headers.Contains("Retry-After"), "429 response must include Retry-After header");
        }
    }

    [Fact]
    public async Task Login_RateLimit_WindowResetsAfterExpiry()
    {
        // spec-test-suite-determinism-129 (task-pin-auth-ratelimit-test-determinism):
        // the framework rate limiters replenish through wall-clock timers with no
        // TimeProvider seam, so this test used to sleep past the real window and
        // raced the replenish timer under load. The API's fixed-window limiter
        // takes its clock from DI instead: advancing the fake clock here expires
        // the window deterministically while the HTTP path, the WindowSeconds
        // config and every assertion stay real.
        var fakeTimeProvider = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:Login:PermitLimit"] = "3",
                        ["RateLimiting:Login:WindowMinutes"] = "1",
                        ["RateLimiting:Login:WindowSeconds"] = "10"
                    });
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton<TimeProvider>(fakeTimeProvider);
                });
            });

        var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var user = new User
            {
                Id = Guid.NewGuid(),
                Username = "reset_window_user",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("TestPass123!"),
                FullName = "Reset Window Test User",
                Role = UserRole.Cashier,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();
        }

        for (int i = 0; i < 3; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new LoginRequest
                {
                    Username = "reset_window_user",
                    Password = "TestPass123!"
                })
            };
            request.Headers.Add("X-Forwarded-For", "203.0.113.105");
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var limitedRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest
            {
                Username = "reset_window_user",
                Password = "TestPass123!"
            })
        };
        limitedRequest.Headers.Add("X-Forwarded-For", "203.0.113.105");
        var limitedResponse = await client.SendAsync(limitedRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);

        // The window is 10 seconds (RateLimiting:Login:WindowSeconds): advancing
        // the injected clock past it fires the limiter's replenish timer and lets
        // the acquire path roll the window — no wall-clock sleep involved, so the
        // reset no longer depends on machine load.
        fakeTimeProvider.Advance(TimeSpan.FromSeconds(10));

        using var afterResetRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest
            {
                Username = "reset_window_user",
                Password = "TestPass123!"
            })
        };
        afterResetRequest.Headers.Add("X-Forwarded-For", "203.0.113.105");
        var afterReset = await client.SendAsync(afterResetRequest);
        Assert.Equal(HttpStatusCode.OK, afterReset.StatusCode);
    }
}
