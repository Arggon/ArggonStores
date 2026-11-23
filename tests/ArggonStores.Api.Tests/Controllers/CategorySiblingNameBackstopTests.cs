using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Common;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Inventory;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;









public class CategorySiblingNameBackstopTests : IClassFixture<PostgreSqlDatabaseFixture<CategorySiblingNameBackstopTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CategorySiblingNameBackstopTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _managerClient = null!;

    private static readonly Guid _rootCategoryId = Guid.Parse("e0000000-0000-0000-0000-000000000001");
    private static readonly Guid _otherRootId = Guid.Parse("e0000000-0000-0000-0000-000000000002");
    private static readonly Guid _childCategoryId = Guid.Parse("e0000000-0000-0000-0000-000000000003");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CategorySiblingNameBackstopTests(PostgreSqlDatabaseFixture<CategorySiblingNameBackstopTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    private static readonly Guid TestStoreId = Guid.Parse("c0000000-0000-0000-0000-000000000730");

    public async Task InitializeAsync()
    {
        _managerClient = _factory.CreateClient();
        _managerClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

        _managerClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateManagerToken());
    }

    public async Task DisposeAsync()
    {
        _managerClient.Dispose();
    }



    [Fact]
    public async Task DuplicateRootSiblingInsert_DirectToDatabase_IsRejectedByUniqueIndex()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        var context = scope.CreateContext();

        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "Backstop" });
        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "BACKSTOP" });

        var exception = await Record.ExceptionAsync(() => context.SaveChangesAsync());

        Assert.NotNull(exception);
        Assert.IsType<DbUpdateException>(exception);
    }

    [Fact]
    public async Task DuplicateChildSiblingInsert_DirectToDatabase_IsRejectedByUniqueIndex()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        var context = scope.CreateContext();

        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "Backstop", ParentCategoryId = _rootCategoryId });
        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "backstop", ParentCategoryId = _rootCategoryId });

        var exception = await Record.ExceptionAsync(() => context.SaveChangesAsync());

        Assert.NotNull(exception);
        Assert.IsType<DbUpdateException>(exception);
    }

    [Fact]
    public async Task UniqueViolation_IsRecognizedByTheSameInspectorTheServiceUses()
    {


        var inspector = _factory.Services.GetRequiredService<IDbExceptionInspector>();

        await using var scope = await _fixture.BeginScopeAsync();
        var context = scope.CreateContext();

        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "Backstop" });
        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "Backstop" });

        var exception = await Record.ExceptionAsync(() => context.SaveChangesAsync());

        Assert.NotNull(exception);
        Assert.IsType<DbUpdateException>(exception);
        Assert.True(inspector.IsUniqueViolation((DbUpdateException)exception!));
    }

    [Fact]
    public async Task SameNameUnderDifferentParents_DirectToDatabase_BothPersist()
    {


        await using var scope = await _fixture.BeginScopeAsync();
        var context = scope.CreateContext();

        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "Twin", ParentCategoryId = _rootCategoryId });
        context.Categories.Add(new Category { Id = Guid.NewGuid(), Name = "Twin", ParentCategoryId = _otherRootId });

        await context.SaveChangesAsync();

        var twins = await context.Categories.AsNoTracking().Where(c => c.Name == "Twin").ToListAsync();
        Assert.Equal(2, twins.Count);
        Assert.Equal(2, twins.Select(c => c.ParentCategoryId).Distinct().Count());
    }



    [Fact]
    public async Task PostCategory_ConcurrentSiblingNameCreation_ExactlyOneWins_OthersGetFriendlyConflict()
    {
        const string raceName = "Race";

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => _managerClient.PostAsJsonAsync("/api/categories", new CreateCategoryRequest { Name = raceName })));




        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.DoesNotContain(responses, r => r.StatusCode == HttpStatusCode.InternalServerError);

        var losers = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(responses.Length - 1, losers.Count);
        foreach (var loser in losers)
        {
            Assert.Equal(CategoryErrorCodes.DuplicateName, await ReadErrorCodeAsync(loser));
        }


        var names = await ListCategoryNamesAsync();
        Assert.Equal(1, names.Count(n => n == raceName));
    }

    [Fact]
    public async Task PutCategory_ConcurrentRenamesCollidingOnSiblingName_ExactlyOneWins_OthersGetFriendlyConflict()
    {



        var responses = await Task.WhenAll(
            _managerClient.PutAsJsonAsync(
                $"/api/categories/{_childCategoryId}",
                new UpdateCategoryRequest { Name = "Clash", ParentCategoryId = null }),
            _managerClient.PutAsJsonAsync(
                $"/api/categories/{_otherRootId}",
                new UpdateCategoryRequest { Name = "Clash" }));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.DoesNotContain(responses, r => r.StatusCode == HttpStatusCode.InternalServerError);

        foreach (var loser in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            Assert.Equal(CategoryErrorCodes.DuplicateName, await ReadErrorCodeAsync(loser));
        }


        var response = await _managerClient.GetAsync("/api/categories");
        response.EnsureSuccessStatusCode();
        var categories = JsonSerializer.Deserialize<List<CategoryListDto>>(
            await response.Content.ReadAsStringAsync(), JsonOptions)!;
        Assert.Equal(1, categories.Count(c => c.Name == "Clash" && c.ParentCategoryId is null));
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

    private async Task SeedTestDataAsync()
    {
        await new TestDataBuilder()
            .WithStore(TestStoreId, "Backstop Test Store", "Test 730", "backstop-730")
            .SaveAsync(_fixture.ConnectionString);
        await using var context = _fixture.CreateContext();
        context.Categories.Add(new Category { Id = _rootCategoryId, Name = "Backstop", OwnerType = OwnerType.Store, OwnerStoreId = TestStoreId });
        context.Categories.Add(new Category { Id = _otherRootId, Name = "SecondRoot", OwnerType = OwnerType.Store, OwnerStoreId = TestStoreId });
        context.Categories.Add(new Category { Id = _childCategoryId, Name = "Anchor", ParentCategoryId = _rootCategoryId, OwnerType = OwnerType.Store, OwnerStoreId = TestStoreId });
        await context.SaveChangesAsync();
    }

    private static string GenerateManagerToken()
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", "testmanager"),
            new(ClaimTypes.Role, "Manager"),
            new("StoreId", TestStoreId.ToString()),
            new(JwtRegisteredClaimNames.Sub, "testmanager"),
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
}
