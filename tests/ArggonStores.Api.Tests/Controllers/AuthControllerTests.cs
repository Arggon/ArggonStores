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
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class AuthControllerTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestUsername = "testcashier";
    private const string TestPassword = "TestPass123!";

    public AuthControllerTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresTest_SuperSecret_Key_For_JWT_2026_256bit_Min",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test",
                        ["RateLimiting:Login:PermitLimit"] = "3",
                        ["RateLimiting:Login:WindowMinutes"] = "1"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    // In Testing env, AddInfrastructure skips Npgsql — just register InMemory
                    var dbName = $"AuthTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        // Seed a test user
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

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
            var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                Username = "nonexistent",
                Password = "wrong"
            });

            if (i < permitLimit)
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            else
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [Fact]
    public async Task Login_RateLimit_NotAppliedToOtherEndpoints()
    {
        using var scope = _factory.Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int>("RateLimiting:Login:PermitLimit");

        for (int i = 0; i < permitLimit + 5; i++)
        {
            var response = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
            {
                RefreshToken = ""
            });
            // Should NOT be rate limited (LoginPolicy only applies to /login)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
            // Should be 400 (BadRequest) because refresh token is empty
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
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
            var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                Username = username,
                Password = password
            });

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
            var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                Username = "nonexistent",
                Password = "wrong"
            });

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
        var dbName = $"RateLimitResetTestDb_{Guid.NewGuid()}";

        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresTest_SuperSecret_Key_For_JWT_2026_256bit_Min",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["RateLimiting:Login:PermitLimit"] = "3",
                        ["RateLimiting:Login:WindowMinutes"] = "1",
                        ["RateLimiting:Login:WindowSeconds"] = "2",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });
                builder.ConfigureServices(services =>
                {
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });

        var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            await context.Database.EnsureCreatedAsync();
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
            var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
            {
                Username = "reset_window_user",
                Password = "TestPass123!"
            });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var limitedResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "reset_window_user",
            Password = "TestPass123!"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(3));

        var afterReset = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "reset_window_user",
            Password = "TestPass123!"
        });
        Assert.Equal(HttpStatusCode.OK, afterReset.StatusCode);
    }
}
