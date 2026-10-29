using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// API tests for <c>TenantContextMiddleware</c> (#1006 S1): JWT and storefront
/// subdomain set <c>ITenantContext</c>; missing claim leaves it unset and
/// <c>[RequireStore]</c> still returns 403.
/// </summary>
public class TenantContextMiddlewareTests
    : IClassFixture<PostgreSqlDatabaseFixture<TenantContextMiddlewareTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid UserWithStoreId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid UserWithoutStoreId = Guid.Parse("33333333-cccc-cccc-cccc-333333333333");

    private readonly PostgreSqlDatabaseFixture<TenantContextMiddlewareTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public TenantContextMiddlewareTests(PostgreSqlDatabaseFixture<TenantContextMiddlewareTests> fixture)
    {
        _fixture = fixture;
        _factory = new TestingPlatformTenantTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task JwtWithStoreId_SetsTenantContext()
    {
        SetAuthorization(UserWithStoreId, StoreId);

        var response = await _client.GetAsync("/__test/tenant-context");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Equal(StoreId, body.StoreId);
    }

    [Fact]
    public async Task JwtMissingStoreId_LeavesTenantUnset_AndRequireStoreReturns403()
    {
        SetAuthorization(UserWithoutStoreId, storeId: null);

        var probe = await _client.GetAsync("/__test/tenant-context");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.HasStore);
        // IntegrationTestFactory uses TestingDefaultPlatformTenantContext (starts as
        // platform). Production TenantContext starts unset; middleware leaves it alone
        // when the JWT has no StoreId, so HasStore stays false and RequireStore → 403.
        Assert.True(body.IsPlatform);
        Assert.Null(body.StoreId);

        // ProductsController is protected by [RequireStore]; missing claim → 403.
        var products = await _client.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.Forbidden, products.StatusCode);
    }

    [Fact]
    public async Task StorefrontSubdomain_SetsTenantContext()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        // Testing probe reuses the storefront subdomain → RunAs path (see middleware).
        var response = await _client.GetAsync("/__test/tenant-context?subdomain=tenant-probe-store");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Equal(StoreId, body.StoreId);
    }

    private void SetAuthorization(Guid userId, Guid? storeId, string role = "Manager")
    {
        var token = GenerateTestToken(userId, role, storeId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid? storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        var store = new Store(
            StoreId,
            "Tenant Probe Store",
            "1 Probe Ave",
            null, null, null, null, null, null,
            "tenant-probe-store",
            now);
        var userWith = new User
        {
            Id = UserWithStoreId,
            Username = "manager-with-store",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager With Store",
            Role = UserRole.Manager,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        };
        var userWithout = new User
        {
            Id = UserWithoutStoreId,
            Username = "manager-no-store",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager Without Store",
            Role = UserRole.Manager,
            StoreId = null,
            IsActive = true,
            CreatedAt = now
        };
        await context.Stores.AddAsync(store);
        await context.Users.AddRangeAsync(userWith, userWithout);
        await context.SaveChangesAsync();
    }

    private sealed class TenantProbeDto
    {
        public bool HasStore { get; set; }
        public bool IsPlatform { get; set; }
        public Guid? StoreId { get; set; }
    }
}
