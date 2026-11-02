using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #1064b: Manager can read own store's accepted Merchant Agreement text;
/// cross-store reads are denied by RequireStore (403).
/// </summary>
public class AgreementAcceptanceEndpointsTests
    : IClassFixture<PostgreSqlDatabaseFixture<AgreementAcceptanceEndpointsTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<AgreementAcceptanceEndpointsTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;

    private static readonly Guid StoreA = Guid.Parse("AAAA1064-0000-4000-8000-000000000001");
    private static readonly Guid StoreB = Guid.Parse("BBBB1064-0000-4000-8000-000000000002");
    private static readonly Guid ManagerAId = Guid.Parse("CCCC1064-0000-4000-8000-000000000003");
    private static readonly Guid ManagerBId = Guid.Parse("DDDD1064-0000-4000-8000-000000000004");

    public AgreementAcceptanceEndpointsTests(PostgreSqlDatabaseFixture<AgreementAcceptanceEndpointsTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();

        var builder = new TestDataBuilder()
            .WithStore(StoreA, "Agreement Store A", "1 Agreement Ave", "agreement-a")
            .WithStore(StoreB, "Agreement Store B", "2 Agreement Ave", "agreement-b")
            .WithUser(ManagerAId, "mgrAgreeA", "Test123!", "Manager A", UserRole.Manager, StoreA)
            .WithUser(ManagerBId, "mgrAgreeB", "Test123!", "Manager B", UserRole.Manager, StoreB);

        await builder.SaveAsync(_fixture.ConnectionString);
        await SeedAcceptanceForStoreAAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task SeedAcceptanceForStoreAAsync()
    {
        await using var context = _fixture.CreateContext();
        var doc = await context.MerchantAgreementDocuments.AsNoTracking()
            .Where(d => d.DocumentType == MerchantAgreementDocumentType.Terms && d.Locale == "es-AR")
            .OrderByDescending(d => d.PublishedAtUtc)
            .FirstAsync();

        var acceptance = MerchantAgreementAcceptance.Create(
            StoreA,
            ManagerAId,
            MerchantAgreementDocumentType.Terms,
            doc.Version,
            doc.Sha256,
            doc.Locale,
            UserRole.Manager,
            ArggonStores.Domain.Configuration.MerchantAgreementOptions.DefaultCheckboxLabelVersion,
            DateTime.UtcNow.AddDays(-2));
        context.MerchantAgreementAcceptances.Add(acceptance);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task GetAcceptedTerms_ManagerOfStoreA_ReturnsOwnAcceptedBody()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreA}/agreement-acceptance/terms");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<MerchantAgreementAcceptedDocumentDto>();
        Assert.NotNull(dto);
        Assert.False(string.IsNullOrWhiteSpace(dto!.BodyText));
        Assert.False(string.IsNullOrWhiteSpace(dto.Version));
        Assert.Equal(64, dto.Sha256.Length);
    }

    [Fact]
    public async Task GetAcceptedTerms_ManagerOfStoreA_RequestingStoreB_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreB}/agreement-acceptance/terms");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAgreementAcceptance_ManagerOfStoreA_RequestingStoreB_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreA, ManagerAId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreB}/agreement-acceptance");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAcceptedTerms_StoreB_WithNoAcceptance_Returns404()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreB, ManagerBId, "Manager"));

        var response = await client.GetAsync($"/api/stores/{StoreB}/agreement-acceptance/terms");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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
