using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class CategoriesControllerTests : IClassFixture<PostgreSqlDatabaseFixture<CategoriesControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CategoriesControllerTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _cashierClient = null!;
    private HttpClient _managerClient = null!;

    // Known IDs seeded via TestDataBuilder
    private static readonly Guid _rootCategoryId = Guid.Parse("f0000000-0000-0000-0000-000000000001");
    private static readonly Guid _subCategoryId = Guid.Parse("f0000000-0000-0000-0000-000000000002");
    private static readonly Guid _emptyRootId = Guid.Parse("f0000000-0000-0000-0000-000000000003");
    private static readonly Guid _seededProductId = Guid.Parse("f0000000-0000-0000-0000-000000000004");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CategoriesControllerTests(PostgreSqlDatabaseFixture<CategoriesControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _cashierClient = _factory.CreateClient();
        _managerClient = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Cashier"));
        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager"));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
        _managerClient.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetCategories_Returns200_WithProductCounts()
    {
        var response = await _cashierClient.GetAsync("/api/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<List<CategoryListDto>>(content, JsonOptions);

        Assert.NotNull(result);
        Assert.NotEmpty(result);

        var sub = result.FirstOrDefault(c => c.Id == _subCategoryId);
        Assert.NotNull(sub);
        Assert.True(sub.ProductCount > 0);
    }

    [Fact]
    public async Task PostCategory_WithManagerToken_Returns201()
    {
        var request = new CreateCategoryRequest { Name = "New Category" };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var created = JsonSerializer.Deserialize<CategoryListDto>(content, JsonOptions);

        Assert.NotNull(created);
        Assert.Equal("New Category", created.Name);
    }

    [Fact]
    public async Task PostCategory_WithCashierToken_Returns403()
    {
        var request = new CreateCategoryRequest { Name = "Forbidden Category" };

        var response = await _cashierClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PutCategory_WithManagerToken_Returns200()
    {
        var request = new UpdateCategoryRequest { Name = "Updated Root" };

        var response = await _managerClient.PutAsJsonAsync($"/api/categories/{_rootCategoryId}", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        var updated = JsonSerializer.Deserialize<CategoryListDto>(content, JsonOptions);

        Assert.NotNull(updated);
        Assert.Equal("Updated Root", updated.Name);
    }

    [Fact]
    public async Task DeleteCategory_WithManagerToken_EmptyCategory_Returns204()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_emptyRootId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteCategory_WithProducts_Returns400_WithErrorMessage()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_subCategoryId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("products", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeleteCategory_WithChildren_Returns400_WithErrorMessage()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_rootCategoryId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("subcategor", content, StringComparison.OrdinalIgnoreCase);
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
            .WithCategory(_rootCategoryId, "Food")
            .WithCategory(_emptyRootId, "EmptyRoot")
            .WithCategory(_subCategoryId, "Dairy", _rootCategoryId)
            .WithProduct(_seededProductId, "CAT_TEST_001", "Whole Milk", UnitType.Unit, 0.10m, _subCategoryId)
            .SaveAsync(_fixture.ConnectionString);
    }
}
