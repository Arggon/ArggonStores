using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Shared.Inventory;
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
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    private static readonly Guid TestStoreId = Guid.Parse("c0000000-0000-0000-0000-000000000729");

    public async Task InitializeAsync()
    {
        _cashierClient = _factory.CreateClient();
        _cashierClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        _managerClient = _factory.CreateClient();
        _managerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

        _cashierClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Cashier", TestStoreId));
        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", TestStoreId));
    }

    public async Task DisposeAsync()
    {
        _cashierClient.Dispose();
        _managerClient.Dispose();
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
        Assert.Equal(CategoryErrorCodes.HasProducts, await ReadErrorCodeAsync(response));
    }

    [Fact]
    public async Task DeleteCategory_WithChildren_Returns400_WithErrorMessage()
    {
        var response = await _managerClient.DeleteAsync($"/api/categories/{_rootCategoryId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("subcategor", content, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CategoryErrorCodes.HasSubcategories, await ReadErrorCodeAsync(response));
    }


    [Fact]
    public async Task PostCategory_DuplicateSiblingName_Returns409_WithStableCode()
    {
        var before = await ListCategoryNamesAsync();
        var request = new CreateCategoryRequest { Name = "Food" };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(CategoryErrorCodes.DuplicateName, await ReadErrorCodeAsync(response));
        Assert.Equal(before, await ListCategoryNamesAsync());
    }

    [Theory]
    [InlineData("food")]
    [InlineData("FOOD")]
    [InlineData("Food ")]
    [InlineData("  Food  ")]
    public async Task PostCategory_SiblingNameIgnoringCaseAndSurroundingWhitespace_Returns409(string duplicateName)
    {
        var request = new CreateCategoryRequest { Name = duplicateName };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(CategoryErrorCodes.DuplicateName, await ReadErrorCodeAsync(response));
    }

    [Fact]
    public async Task PostCategory_AccentedSiblingName_IgnoringCase_Returns409()
    {
        var created = await _managerClient.PostAsJsonAsync("/api/categories", new CreateCategoryRequest { Name = "Lácteos" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var duplicate = await _managerClient.PostAsJsonAsync("/api/categories", new CreateCategoryRequest { Name = "lácteos" });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(CategoryErrorCodes.DuplicateName, await ReadErrorCodeAsync(duplicate));
    }

    [Fact]
    public async Task PostCategory_SameNameUnderDifferentParent_IsAllowed()
    {
        var request = new CreateCategoryRequest { Name = "Dairy", ParentCategoryId = _emptyRootId };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = JsonSerializer.Deserialize<CategoryListDto>(
            await response.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("Dairy", created.Name);
        Assert.Equal(_emptyRootId, created.ParentCategoryId);
    }

    [Fact]
    public async Task PostCategory_SameNameUnderSameParent_Returns409_AndKeepsBothSiblingsApart()
    {
        var first = await _managerClient.PostAsJsonAsync(
            "/api/categories", new CreateCategoryRequest { Name = "Seasonal", ParentCategoryId = _rootCategoryId });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await _managerClient.PostAsJsonAsync(
            "/api/categories", new CreateCategoryRequest { Name = "Seasonal", ParentCategoryId = _rootCategoryId });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(1, (await ListCategoryNamesAsync()).Count(n => n == "Seasonal"));
    }

    [Fact]
    public async Task PostCategory_SurroundingWhitespace_IsTrimmedBeforeStoring()
    {
        var request = new CreateCategoryRequest { Name = "  Frozen  " };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = JsonSerializer.Deserialize<CategoryListDto>(
            await response.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("Frozen", created.Name);
    }

    [Fact]
    public async Task PostCategory_BlankName_Returns400_WithStableCode()
    {
        var response = await _managerClient.PostAsJsonAsync("/api/categories", new CreateCategoryRequest { Name = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CategoryErrorCodes.NameRequired, await ReadErrorCodeAsync(response));
    }

    [Fact]
    public async Task PostCategory_UnknownParent_Returns400_WithStableCode()
    {
        var request = new CreateCategoryRequest { Name = "Orphan", ParentCategoryId = Guid.NewGuid() };

        var response = await _managerClient.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CategoryErrorCodes.ParentNotFound, await ReadErrorCodeAsync(response));
    }

    [Fact]
    public async Task PutCategory_RenameToExistingSiblingName_Returns409_WithStableCode()
    {
        var request = new UpdateCategoryRequest { Name = "Food" };

        var response = await _managerClient.PutAsJsonAsync($"/api/categories/{_emptyRootId}", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(CategoryErrorCodes.DuplicateName, await ReadErrorCodeAsync(response));
        Assert.Contains("EmptyRoot", await ListCategoryNamesAsync());
    }

    [Fact]
    public async Task PutCategory_KeepingItsOwnName_Returns200()
    {
        var request = new UpdateCategoryRequest { Name = "EmptyRoot" };

        var response = await _managerClient.PutAsJsonAsync($"/api/categories/{_emptyRootId}", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PutCategory_MoveUnderDifferentParentKeepingItsName_Returns200()
    {
        var request = new UpdateCategoryRequest { Name = "Dairy", ParentCategoryId = _emptyRootId };

        var response = await _managerClient.PutAsJsonAsync($"/api/categories/{_subCategoryId}", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = JsonSerializer.Deserialize<CategoryListDto>(
            await response.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(_emptyRootId, updated.ParentCategoryId);
    }

    [Fact]
    public async Task PutCategory_BlankName_Returns400_WithStableCode()
    {
        var response = await _managerClient.PutAsJsonAsync(
            $"/api/categories/{_emptyRootId}", new UpdateCategoryRequest { Name = " " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CategoryErrorCodes.NameRequired, await ReadErrorCodeAsync(response));
    }


    [Fact]
    public async Task GetCategoryById_SecondSeededStoreCategory_FirstStoreManagerReadsSeededCategory()
    {
        var secondStoreId = Guid.Parse("c0000000-0000-0000-0000-000000000732");
        var secondCategoryId = Guid.Parse("f0000000-0000-0000-0000-000000000005");

        await new TestDataBuilder()
            .WithStore(secondStoreId, "Second Test Store", "Test 732", "categories-second-732")
            .WithCategory(secondCategoryId, "Second Store Category", ownerStoreId: secondStoreId)
            .SaveAsync(_fixture.ConnectionString);

        var response = await _managerClient.GetAsync($"/api/categories/{secondCategoryId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = JsonSerializer.Deserialize<CategoryListDto>(
            await response.Content.ReadAsStringAsync(), JsonOptions);

        Assert.NotNull(result);
        Assert.Equal(secondCategoryId, result.Id);
        Assert.Equal("Second Store Category", result.Name);

        var listResponse = await _managerClient.GetAsync("/api/categories");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listed = JsonSerializer.Deserialize<List<CategoryListDto>>(
            await listResponse.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(listed);
        Assert.Contains(listed, c => c.Id == secondCategoryId);
    }

    [Fact]
    public async Task UpdateCategory_SecondSeededStoreCategory_FirstStoreManagerReturns403AndUnchanged()
    {
        var secondStoreId = Guid.Parse("c0000000-0000-0000-0000-000000000732");
        var secondCategoryId = Guid.Parse("f0000000-0000-0000-0000-000000000005");

        await new TestDataBuilder()
            .WithStore(secondStoreId, "Second Test Store", "Test 732", "categories-second-732")
            .WithCategory(secondCategoryId, "Second Store Category", ownerStoreId: secondStoreId)
            .SaveAsync(_fixture.ConnectionString);

        using var secondStoreManagerClient = _factory.CreateClient();
        secondStoreManagerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        secondStoreManagerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", secondStoreId));

        var request = new UpdateCategoryRequest { Name = "Renamed By First Store" };

        var response = await _managerClient.PutAsJsonAsync($"/api/categories/{secondCategoryId}", request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var verifyResponse = await secondStoreManagerClient.GetAsync($"/api/categories/{secondCategoryId}");

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);

        var unchanged = JsonSerializer.Deserialize<CategoryListDto>(
            await verifyResponse.Content.ReadAsStringAsync(), JsonOptions);

        Assert.NotNull(unchanged);
        Assert.Equal(secondCategoryId, unchanged.Id);
        Assert.Equal("Second Store Category", unchanged.Name);
    }

    [Fact]
    public async Task DeleteCategory_SecondSeededStoreCategory_FirstStoreManagerReturns403AndUnchanged()
    {
        var secondStoreId = Guid.Parse("c0000000-0000-0000-0000-000000000732");
        var secondCategoryId = Guid.Parse("f0000000-0000-0000-0000-000000000005");

        await new TestDataBuilder()
            .WithStore(secondStoreId, "Second Test Store", "Test 732", "categories-second-732")
            .WithCategory(secondCategoryId, "Second Store Category", ownerStoreId: secondStoreId)
            .SaveAsync(_fixture.ConnectionString);

        using var secondStoreManagerClient = _factory.CreateClient();
        secondStoreManagerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        secondStoreManagerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", secondStoreId));

        var response = await _managerClient.DeleteAsync($"/api/categories/{secondCategoryId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var verifyResponse = await secondStoreManagerClient.GetAsync($"/api/categories/{secondCategoryId}");

        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);

        var unchanged = JsonSerializer.Deserialize<CategoryListDto>(
            await verifyResponse.Content.ReadAsStringAsync(), JsonOptions);

        Assert.NotNull(unchanged);
        Assert.Equal(secondCategoryId, unchanged.Id);
        Assert.Equal("Second Store Category", unchanged.Name);
    }

    private async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty(CategoryErrorCodes.CodeKey, out var code)
            ? code.GetString()
            : null;
    }

    private async Task<List<string>> ListCategoryNamesAsync()
    {
        var response = await _managerClient.GetAsync("/api/categories");
        response.EnsureSuccessStatusCode();
        var result = JsonSerializer.Deserialize<List<CategoryListDto>>(
            await response.Content.ReadAsStringAsync(), JsonOptions);
        return result!.Select(c => c.Name).ToList();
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
            .WithStore(TestStoreId, "Categories Test Store", "Test 729", "categories-729")
            .WithCategory(_rootCategoryId, "Food", ownerStoreId: TestStoreId)
            .WithCategory(_emptyRootId, "EmptyRoot", ownerStoreId: TestStoreId)
            .WithCategory(_subCategoryId, "Dairy", _rootCategoryId, TestStoreId)
            .WithProduct(_seededProductId, "CAT_TEST_001", "Whole Milk", UnitType.Unit, 0.10m, _subCategoryId)
            .SaveAsync(_fixture.ConnectionString);
    }
}
