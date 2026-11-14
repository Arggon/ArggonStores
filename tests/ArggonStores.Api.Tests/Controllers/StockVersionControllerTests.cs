using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class StockVersionControllerTests : IClassFixture<PostgreSqlDatabaseFixture<StockVersionControllerTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ManagerUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");

    private readonly PostgreSqlDatabaseFixture<StockVersionControllerTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StockVersionControllerTests(PostgreSqlDatabaseFixture<StockVersionControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        // #928: staff tokens are only honoured while their store exists and is active.
        await new TestDataBuilder().WithStore(StoreId, "Stock Version Store", "Addr", "stock-version-store").SaveAsync(_fixture.ConnectionString);
        SetAuthorization(ManagerUserId);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task GetStockVersion_WhenNoVersionStored_ReturnsZero()
    {
        var response = await _client.GetAsync($"/api/stores/{StoreId}/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.Equal("0", body!.StockVersion);
    }

    [Fact]
    public async Task GetStockVersion_ReturnsStoredVersion()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IStockVersionService>();
            await service.BumpAsync(StoreId);
        }

        var response = await _client.GetAsync($"/api/stores/{StoreId}/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.NotEqual("0", body!.StockVersion);
    }

    [Fact]
    public async Task GetStockVersion_AfterBump_ReturnsDifferentVersion()
    {
        var firstResponse = await _client.GetAsync($"/api/stores/{StoreId}/version");
        var first = await firstResponse.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);

        using (var scope = _factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IStockVersionService>();
            await service.BumpAsync(StoreId);
        }

        var secondResponse = await _client.GetAsync($"/api/stores/{StoreId}/version");
        var second = await secondResponse.Content.ReadFromJsonAsync<StockVersionResponse>(JsonOptions);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first!.StockVersion, second!.StockVersion);
    }

    [Fact]
    public async Task GetStockVersion_WithoutAuthorization_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        var response = await client.GetAsync($"/api/stores/{StoreId}/version");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        client.Dispose();
    }

    private void SetAuthorization(Guid userId)
    {
        var token = GenerateTestToken(userId, "Manager", StoreId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new("StoreId", storeId.ToString()),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class StockVersionResponse
    {
        public string StockVersion { get; set; } = null!;
    }
}
