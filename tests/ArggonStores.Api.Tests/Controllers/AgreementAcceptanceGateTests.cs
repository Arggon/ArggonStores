using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Legal M1 on #1299: <c>POST /api/stores/{id}/agreement-acceptance</c> sits behind the same
/// default-off <c>MerchantAgreement:Published</c> switch as self-signup. While closed it returns
/// 400 <c>MerchantAgreement.AcceptanceClosed</c> and writes NO acceptance row (counted in the
/// real Postgres table, before and after). When opened explicitly it records the acceptances.
/// </summary>
public class AgreementAcceptanceGateTests
    : IClassFixture<PostgreSqlDatabaseFixture<AgreementAcceptanceGateTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<AgreementAcceptanceGateTests> _fixture;

    private static readonly Guid StoreId = Guid.Parse("AAAA1299-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("CCCC1299-0000-4000-8000-000000000003");

    private static readonly object FullAcceptance = new { acceptTerms = true, acceptDpa = true, locale = "es-AR" };

    public AgreementAcceptanceGateTests(PostgreSqlDatabaseFixture<AgreementAcceptanceGateTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Gate Accept Store", "1 Gate Ave", "gate-accept")
            .WithUser(ManagerId, "mgrGateAccept", "Test123!", "Manager Gate", UserRole.Manager, StoreId)
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<int> CountAcceptanceRowsAsync()
    {
        await using var context = _fixture.CreateContext();
        return await context.MerchantAgreementAcceptances.IgnoreQueryFilters().CountAsync();
    }

    private static HttpClient ManagerClient(IntegrationTestFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        return client;
    }

    [Fact]
    public async Task Accept_GateOffByDefault_Returns400AcceptanceClosed_AndWritesNoRow()
    {
        // No MerchantAgreement:Published key at all: the shipped default.
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var client = ManagerClient(factory);
        var before = await CountAcceptanceRowsAsync();

        var response = await client.PostAsJsonAsync($"/api/stores/{StoreId}/agreement-acceptance", FullAcceptance);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(MerchantAgreementErrorCodes.AcceptanceClosed, doc.RootElement.GetProperty(CartErrorCodes.CodeKey).GetString());
        Assert.Equal(MerchantAgreementErrorCodes.AcceptanceClosedDetailEn, doc.RootElement.GetProperty(MerchantAgreementErrorCodes.DetailEnKey).GetString());
        Assert.Contains("borradores", doc.RootElement.GetProperty("detail").GetString());
        Assert.Equal(before, await CountAcceptanceRowsAsync());
    }

    [Theory]
    [InlineData("false")]
    [InlineData("False")]
    public async Task Accept_GateExplicitlyFalse_Returns400AcceptanceClosed_AndWritesNoRow(string value)
    {
        using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?> { ["MerchantAgreement:Published"] = value });
        using var client = ManagerClient(factory);
        var before = await CountAcceptanceRowsAsync();

        var response = await client.PostAsJsonAsync($"/api/stores/{StoreId}/agreement-acceptance", FullAcceptance);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(MerchantAgreementErrorCodes.AcceptanceClosed, await response.Content.ReadAsStringAsync());
        Assert.Equal(before, await CountAcceptanceRowsAsync());
    }

    [Fact]
    public async Task Accept_LegacySelfSignupEnabledKey_DoesNotOpenAcceptance()
    {
        using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?> { ["MerchantAgreement:SelfSignupEnabled"] = "true" });
        using var client = ManagerClient(factory);
        var before = await CountAcceptanceRowsAsync();

        var response = await client.PostAsJsonAsync($"/api/stores/{StoreId}/agreement-acceptance", FullAcceptance);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(MerchantAgreementErrorCodes.AcceptanceClosed, await response.Content.ReadAsStringAsync());
        Assert.Equal(before, await CountAcceptanceRowsAsync());
    }

    [Fact]
    public async Task Accept_GateOn_Returns200_AndRecordsBothAcceptances()
    {
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, IntegrationTestFactory.AgreementPublishedConfig);
        using var client = ManagerClient(factory);
        var before = await CountAcceptanceRowsAsync();

        var response = await client.PostAsJsonAsync($"/api/stores/{StoreId}/agreement-acceptance", FullAcceptance);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var status = await response.Content.ReadFromJsonAsync<MerchantAgreementAcceptanceStatusDto>();
        Assert.NotNull(status);
        Assert.True(status!.AllCurrent);
        Assert.Equal(before + 2, await CountAcceptanceRowsAsync());
    }

    private static string GenerateTestToken(Guid storeId, Guid userId, string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("StoreId", storeId.ToString()),
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"user-{userId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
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
