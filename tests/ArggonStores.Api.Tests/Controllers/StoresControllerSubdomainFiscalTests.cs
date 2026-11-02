using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #926: GET /api/stores/subdomain/{subdomain} must not return another tenant's fiscal
/// fields. Own-store staff still get full <see cref="StoreDto"/>; anonymous public
/// reads stay on GET /api/public/stores/{subdomain}.
/// </summary>
public class StoresControllerSubdomainFiscalTests
    : IClassFixture<PostgreSqlDatabaseFixture<StoresControllerSubdomainFiscalTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("a1111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreBId = Guid.Parse("b2222222-2222-2222-2222-222222222222");
    private const string StoreASubdomain = "store-a-926";
    private const string StoreBSubdomain = "store-b-926";
    private const string StoreBCuit = "20123456786";
    private const string StoreBLegalName = "Store B Fiscal SRL";

    private readonly PostgreSqlDatabaseFixture<StoresControllerSubdomainFiscalTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _anonymous = null!;
    private HttpClient _storeAStaff = null!;
    private HttpClient _storeBStaff = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StoresControllerSubdomainFiscalTests(
        PostgreSqlDatabaseFixture<StoresControllerSubdomainFiscalTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _anonymous = _factory.CreateClient();
        _storeAStaff = _factory.CreateClient();
        _storeBStaff = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedAsync();

        _storeAStaff.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Cashier", StoreAId));
        _storeBStaff.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", StoreBId));
    }

    public async Task DisposeAsync()
    {
        _anonymous.Dispose();
        _storeAStaff.Dispose();
        _storeBStaff.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetBySubdomain_CrossTenantStaff_Returns403_AndDoesNotLeakFiscalFields()
    {
        var response = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreBCuit, body, StringComparison.Ordinal);
        Assert.DoesNotContain(StoreBLegalName, body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetBySubdomain_OwnStoreStaff_Returns200_WithFiscalFields()
    {
        var response = await _storeBStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreBId, store.Id);
        Assert.Equal(StoreBCuit, store.Cuit);
        Assert.Equal(StoreBLegalName, store.LegalName);
        Assert.Equal("901-123456-7", store.GrossIncomeNumber);
        Assert.Equal(IvaCondition.Monotributo.ToString(), store.IvaCondition);
    }

    [Fact]
    public async Task GetBySubdomain_OwnStoreCashier_Returns200()
    {
        var response = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreASubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreAId, store.Id);
        Assert.Equal(StoreASubdomain, store.Subdomain);
    }

    [Fact]
    public async Task GetBySubdomain_Anonymous_Returns401()
    {
        var response = await _anonymous.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreBCuit, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublicGetBySubdomain_Anonymous_ReturnsPublicFields_WithoutFiscal()
    {
        var response = await _anonymous.GetAsync($"/api/public/stores/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreBCuit, body, StringComparison.Ordinal);
        Assert.DoesNotContain(StoreBLegalName, body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("grossIncomeNumber", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ivaCondition", body, StringComparison.OrdinalIgnoreCase);

        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreBId, store.Id);
        Assert.Equal(StoreBSubdomain, store.Subdomain);
        Assert.False(string.IsNullOrWhiteSpace(store.Name));
    }

    [Fact]
    public async Task GetBySubdomain_UnknownSubdomain_Returns404()
    {
        var response = await _storeAStaff.GetAsync("/api/stores/subdomain/no-such-store-926");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task SeedAsync()
    {
        await using var ctx = _fixture.CreateContext();
        var now = DateTime.UtcNow;

        var storeA = new Store(StoreAId, "Store A", "Addr A", null, null, null, null, null, null, StoreASubdomain, now);
        var storeB = new Store(StoreBId, "Store B", "Addr B", null, null, null, null, null, null, StoreBSubdomain, now);
        storeB.UpdateFiscalData(
            StoreBCuit,
            StoreBLegalName,
            IvaCondition.Monotributo,
            "901-123456-7",
            new DateOnly(2020, 3, 1));

        ctx.Stores.Add(storeA);
        ctx.Stores.Add(storeB);
        await ctx.SaveChangesAsync();
    }

    private static string GenerateTestToken(string role, Guid storeId)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLowerInvariant()}-926"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLowerInvariant()}-926"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("StoreId", storeId.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
