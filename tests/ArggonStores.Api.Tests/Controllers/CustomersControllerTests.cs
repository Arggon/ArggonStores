using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Shared.Customers;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class CustomersControllerTests : IClassFixture<PostgreSqlDatabaseFixture<CustomersControllerTests>>, IAsyncLifetime
{
    private static readonly Guid StoreA = Guid.Parse("a1a1a1a1-0000-0000-0000-000000000001");
    private static readonly Guid StoreB = Guid.Parse("b2b2b2b2-0000-0000-0000-000000000002");

    private readonly PostgreSqlDatabaseFixture<CustomersControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;

    public CustomersControllerTests(PostgreSqlDatabaseFixture<CustomersControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreA, "Almacén A", "Calle 1", "almacen-a")
            .WithStore(StoreB, "Almacén B", "Calle 2", "almacen-b")
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient Client(string role, Guid store)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(role, store));
        return client;
    }

    [Fact]
    public async Task Crud_RoundTrip_WorksForManager()
    {
        using var client = Client("Manager", StoreA);

        var create = await client.PostAsJsonAsync("/api/customers", new SaveStoreCustomerRequest
        {
            FullName = "  María Gómez ",
            DocumentNumber = "20-12345678-6",
            Email = "Maria@Example.com",
            Phone = "11 5555-5555"
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<StoreCustomerDto>();
        Assert.NotNull(created);
        Assert.Equal("María Gómez", created!.FullName);
        Assert.Equal("maria@example.com", created.Email);
        Assert.Equal(0, created.OrderCount);

        var list = await client.GetFromJsonAsync<List<StoreCustomerDto>>("/api/customers?search=gómez");
        Assert.Single(list!);

        var update = await client.PutAsJsonAsync($"/api/customers/{created.Id}", new SaveStoreCustomerRequest { FullName = "María José Gómez", Notes = "Fiado los viernes" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<StoreCustomerDto>();
        Assert.Equal("María José Gómez", updated!.FullName);
        Assert.Null(updated.Email);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/customers/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/customers/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task Customers_AreIsolatedPerStore()
    {
        using var a = Client("Manager", StoreA);
        using var b = Client("Manager", StoreB);
        var created = await (await a.PostAsJsonAsync("/api/customers", new SaveStoreCustomerRequest { FullName = "Juan Pérez" }))
            .Content.ReadFromJsonAsync<StoreCustomerDto>();

        Assert.Empty((await b.GetFromJsonAsync<List<StoreCustomerDto>>("/api/customers"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/customers/{created!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PutAsJsonAsync($"/api/customers/{created.Id}", new SaveStoreCustomerRequest { FullName = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/customers/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task DuplicateEmail_InSameStore_Returns409()
    {
        using var client = Client("Manager", StoreA);
        await client.PostAsJsonAsync("/api/customers", new SaveStoreCustomerRequest { FullName = "Ana", Email = "ana@example.com" });
        var dup = await client.PostAsJsonAsync("/api/customers", new SaveStoreCustomerRequest { FullName = "Ana 2", Email = "ANA@example.com" });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("Ana", "no-es-un-email")]
    public async Task InvalidData_Returns400(string name, string? email)
    {
        using var client = Client("Manager", StoreA);
        var res = await client.PostAsJsonAsync("/api/customers", new SaveStoreCustomerRequest { FullName = name, Email = email });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Cashier_IsForbidden()
    {
        using var client = Client("Cashier", StoreA);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/customers")).StatusCode);
    }

    private static string Token(string role, Guid storeId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"));
        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("StoreId", storeId.ToString()),
        };
        var token = new JwtSecurityToken("ArggonStores", "ArggonStores", claims, expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
