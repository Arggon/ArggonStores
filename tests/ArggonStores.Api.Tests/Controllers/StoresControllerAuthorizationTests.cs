using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;








public class StoresControllerAuthorizationTests : IClassFixture<PostgreSqlDatabaseFixture<StoresControllerAuthorizationTests>>, IAsyncLifetime
{

    private static readonly Guid _activeStoreId = Guid.Parse("91111111-1111-1111-1111-111111111111");
    private static readonly Guid _inactiveStoreId = Guid.Parse("92222222-2222-2222-2222-222222222222");

    private readonly PostgreSqlDatabaseFixture<StoresControllerAuthorizationTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _anonymousClient = null!;
    private HttpClient _cashierClient = null!;
    private HttpClient _managerClient = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StoresControllerAuthorizationTests(PostgreSqlDatabaseFixture<StoresControllerAuthorizationTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _anonymousClient = _factory.CreateClient();
        _anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _cashierClient = _factory.CreateClient();
        _cashierClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _managerClient = _factory.CreateClient();
        _managerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();



        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Cashier", _activeStoreId));
        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", _activeStoreId));
    }

    public async Task DisposeAsync()
    {
        _anonymousClient.Dispose();
        _cashierClient.Dispose();
        _managerClient.Dispose();
    }

    [Fact]
    public async Task GetAll_WithoutToken_Returns401()
    {
        var response = await _anonymousClient.GetAsync("/api/stores");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_WithCashierToken_Returns403()
    {
        var response = await _cashierClient.GetAsync("/api/stores");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_WithManagerOfStoreA_ReturnsOnlyStoreA()
    {
        var response = await _managerClient.GetAsync("/api/stores");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var stores = await response.Content.ReadFromJsonAsync<List<StoreSummaryDto>>(JsonOptions);
        Assert.NotNull(stores);
        var store = Assert.Single(stores);
        Assert.Equal(_activeStoreId, store.Id);

        Assert.DoesNotContain(stores, s => s.Id == _inactiveStoreId);
    }



    [Fact]
    public async Task GetAll_WithManagerOfInactiveStoreB_Returns401()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", _inactiveStoreId));

        var response = await client.GetAsync("/api/stores");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_WithManagerTokenWithoutStoreClaim_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager"));

        var response = await client.GetAsync("/api/stores");




        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_WithClaimForMissingStore_Returns401()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", Guid.NewGuid()));

        var response = await client.GetAsync("/api/stores");





        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string GenerateTestToken(string role = "Cashier", Guid? storeId = null, string? fullName = null)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        if (fullName is not null)
            claims.Add(new Claim("FullName", fullName));

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task SeedTestDataAsync()
    {
        await new TestDataBuilder()
            .WithStore(_activeStoreId, "Active Store", "Av. Siempre Viva 742", "active-store-authz")
            .WithInactiveStore(_inactiveStoreId, "Inactive Store", "Calle Falsa 123", "inactive-store-authz")
            .SaveAsync(_fixture.ConnectionString);
    }
}
