using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Services;

public class RefreshTokenServiceTests : IClassFixture<PostgreSqlDatabaseFixture<RefreshTokenServiceTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<RefreshTokenServiceTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestUsername = "testuser_refresh_svc";
    private const string TestPassword = "TestPass123!";
    private Guid _userId;

    public RefreshTokenServiceTests(PostgreSqlDatabaseFixture<RefreshTokenServiceTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:RefreshTokenExpiryDays"] = "7"
                    });
                });
            }));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = TestUsername,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(TestPassword),
            FullName = "Refresh Service Test User",
            Role = UserRole.Cashier,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        _userId = user.Id;
        context.Users.Add(user);
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task test_issue_token_creates_persisted_token()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var issued = await service.IssueRefreshTokenAsync(_userId, null);

        Assert.NotNull(issued);
        Assert.NotEmpty(issued.RawToken);
        Assert.NotNull(issued.Token);
        Assert.Equal(_userId, issued.Token.UserId);

        var stored = await context.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(rt => rt.TokenHash == issued.Token.TokenHash);
        Assert.NotNull(stored);
        Assert.Equal(issued.Token.Id, stored.Id);
    }

    [Fact]
    public async Task test_rotate_token_invalidates_old()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var issued = await service.IssueRefreshTokenAsync(_userId, null);
        var oldTokenHash = issued.Token.TokenHash;

        var rotated = await service.ValidateAndRotateAsync(issued.RawToken, null);
        Assert.NotNull(rotated);
        Assert.NotEqual(issued.RawToken, rotated.RawToken);

        var oldToken = await context.RefreshTokens
            .AsNoTracking()
            .FirstAsync(rt => rt.TokenHash == oldTokenHash);
        Assert.NotNull(oldToken.RevokedAt);
    }

    [Fact]
    public async Task test_reuse_detected_after_rotation()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var issued = await service.IssueRefreshTokenAsync(_userId, null);

        var rotated = await service.ValidateAndRotateAsync(issued.RawToken, null);
        Assert.NotNull(rotated);

        var reuse = await service.ValidateAndRotateAsync(issued.RawToken, null);
        Assert.Null(reuse);

        var allTokens = await context.RefreshTokens
            .Where(rt => rt.UserId == _userId)
            .ToListAsync();
        Assert.All(allTokens, t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public async Task test_revoke_async_revokes_token()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var issued = await service.IssueRefreshTokenAsync(_userId, null);
        Assert.NotNull(issued);

        await service.RevokeAsync(issued.RawToken);

        var stored = await context.RefreshTokens
            .AsNoTracking()
            .FirstAsync(rt => rt.Id == issued.Token.Id);
        Assert.NotNull(stored.RevokedAt);

        var rotateAfterRevoke = await service.ValidateAndRotateAsync(issued.RawToken, null);
        Assert.Null(rotateAfterRevoke);
    }

    [Fact]
    public async Task test_revoke_async_with_empty_token_does_not_throw()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();

        await service.RevokeAsync("");
        await service.RevokeAsync(null!);
    }

    [Fact]
    public async Task test_revoke_async_revokes_correct_token_only()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var token1 = await service.IssueRefreshTokenAsync(_userId, null);
        var token2 = await service.IssueRefreshTokenAsync(_userId, null);
        Assert.NotNull(token1);
        Assert.NotNull(token2);

        await service.RevokeAsync(token1.RawToken);

        var stored1 = await context.RefreshTokens
            .AsNoTracking()
            .FirstAsync(rt => rt.Id == token1.Token.Id);
        Assert.NotNull(stored1.RevokedAt);

        var stored2 = await context.RefreshTokens
            .AsNoTracking()
            .FirstAsync(rt => rt.Id == token2.Token.Id);
        Assert.Null(stored2.RevokedAt);
    }

    [Fact]
    public async Task test_revoke_async_with_rotated_stale_token_leaves_successor_usable()
    {
        // Row-scoped revocation contract (spec-refresh-tokens-089): logout with a
        // stale (already rotated) head revokes only that row and must NOT wipe the
        // family — the successor head stays usable. That is exactly why the client
        // has to resolve the CURRENT head under its refresh lock at logout
        // (bug-logout-revokes-a-stale-persisted-refresh-head): a stale revoke here
        // is a server-side no-op and the live head would survive logout.
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();

        var issued = await service.IssueRefreshTokenAsync(_userId, null);

        var rotated = await service.ValidateAndRotateAsync(issued.RawToken, null);
        Assert.NotNull(rotated);

        await service.RevokeAsync(issued.RawToken);

        var successor = await service.ValidateAndRotateAsync(rotated.RawToken, null);
        Assert.NotNull(successor);
        Assert.NotEqual(rotated.RawToken, successor.RawToken);
    }
}
