using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Shared.Reports;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class ReportsControllerTests : IClassFixture<PostgreSqlDatabaseFixture<ReportsControllerTests>>, IAsyncLifetime
{
    private static readonly Guid StoreA = Guid.Parse("c3c3c3c3-0000-0000-0000-000000000003");
    private readonly PostgreSqlDatabaseFixture<ReportsControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;

    public ReportsControllerTests(PostgreSqlDatabaseFixture<ReportsControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder().WithStore(StoreA, "Almacén Reportes", "Calle 3", "almacen-reportes").SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient Client(string role)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(role, StoreA));
        return client;
    }

    [Fact]
    public async Task Manager_GetsReport_ForRequestedRange()
    {
        using var client = Client("Manager");
        var res = await client.GetAsync("/api/reports?from=2026-10-01&to=2026-10-07");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var report = await res.Content.ReadFromJsonAsync<StoreReportResponse>();
        Assert.Equal(7, report!.SalesByDay.Count);
        Assert.Equal(0, report.SaleCount);
    }

    [Fact]
    public async Task InvertedRange_Returns400()
    {
        using var client = Client("Manager");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports?from=2026-10-07&to=2026-10-01")).StatusCode);
    }

    [Fact]
    public async Task Cashier_IsForbidden()
    {
        using var client = Client("Cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/reports")).StatusCode);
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
