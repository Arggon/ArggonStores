using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Services;

public class RefreshTokenServiceTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestUsername = "testuser_refresh_svc";
    private const string TestPassword = "TestPass123!";
    private Guid _userId;

    public RefreshTokenServiceTests()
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
                        ["Jwt:RefreshTokenExpiryDays"] = "7",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"RefreshSvcTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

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
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task test_issue_token_creates_persisted_token()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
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
        var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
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
        var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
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
        var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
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
        var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();

        await service.RevokeAsync("");
        await service.RevokeAsync(null!);
    }

    [Fact]
    public async Task test_revoke_async_revokes_correct_token_only()
    {
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<RefreshTokenService>();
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
}
