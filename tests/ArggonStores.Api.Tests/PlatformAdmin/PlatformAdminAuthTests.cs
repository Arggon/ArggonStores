using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>
/// #1093 S1 arch tests A1–A4, A8 (injected claim), A9 (wrong tid/iss/aud) against the stub ping.
/// </summary>
public class PlatformAdminAuthTests : IClassFixture<PostgreSqlDatabaseFixture<PlatformAdminAuthTests>>, IAsyncLifetime
{
    private const string TenantId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Audience = "api://arggonstores-platform-admin-test";
    private const string AdminGroupId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private const string StaffAudience = "ArggonStores";
    private static readonly string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";

    private static readonly Guid StoreId = Guid.Parse("91111111-1111-1111-1111-111111111111");

    private readonly PostgreSqlDatabaseFixture<PlatformAdminAuthTests> _fixture;
    private IntegrationTestFactory _factory = null!;

    public PlatformAdminAuthTests(PostgreSqlDatabaseFixture<PlatformAdminAuthTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        _factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["PlatformAdmin:Enabled"] = "true",
                ["PlatformAdmin:TenantId"] = TenantId,
                ["PlatformAdmin:Audience"] = Audience,
                ["PlatformAdmin:AdminGroupId"] = AdminGroupId,
                ["PlatformAdmin:Authority"] = Issuer,
                ["PlatformAdmin:ForbiddenAudiences:0"] = StaffAudience,
                ["PlatformAdmin:ForbiddenAuthorizedParties:0"] = "staff-client-id",
            });
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "PA Store", "Calle 1", "pa-auth-store")
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task A1_AppIssuedJwt_OnAdminEndpoint_IsRejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateStaffToken(role: "Manager", storeId: StoreId));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A1_ValidAdminToken_OnAdminEndpoint_Returns200()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken());

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A2_TokenWithStoreIdAndAdminGroup_RejectedOnAdmin()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(storeId: StoreId));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A2_AdminSchemeTokenWithStoreId_RejectedOnStore()
    {
        // M2 store side: admin-scheme token that also carries StoreId is rejected (401/403).
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(storeId: StoreId));

        var response = await client.GetAsync("/api/stores");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for admin+StoreId on store route, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A3_AdminToken_OnStoreEndpoint_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken());

        var response = await client.GetAsync("/api/stores");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A3_AdminToken_OnProductsEndpoint_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken());

        var response = await client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A4_AdminPrincipal_Mapping_RejectsStoreId()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(storeId: StoreId));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 when StoreId present, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A8_InjectedAdminGroupOnAppToken_StillRejectedOnAdmin()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateStaffToken(
                role: "Manager",
                storeId: StoreId,
                extraClaims: [new Claim(PlatformAdminAuthDefaults.GroupsClaimType, AdminGroupId)]));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A9_WrongTenantId_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(tid: "ffffffff-ffff-ffff-ffff-ffffffffffff"));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A9_WrongIssuer_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                issuer: "https://login.microsoftonline.com/common/v2.0"));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A9_ForeignStaffAudience_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(audience: StaffAudience));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A9_StaffAzp_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                extraClaims: [new Claim("azp", "staff-client-id")]));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task F19_KillSwitchOff_AdminEndpointReturns404()
    {
        await using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["PlatformAdmin:Enabled"] = "false",
                ["PlatformAdmin:TenantId"] = TenantId,
                ["PlatformAdmin:Audience"] = Audience,
                ["PlatformAdmin:AdminGroupId"] = AdminGroupId,
                ["PlatformAdmin:Authority"] = Issuer,
            });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken());

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task F19_KillSwitchOff_AnonymousAlso404()
    {
        await using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["PlatformAdmin:Enabled"] = "false",
            });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string CreateAdminToken(
        string? tid = null,
        string? issuer = null,
        string? audience = null,
        Guid? storeId = null,
        Claim[]? extraClaims = null)
    {
        var claims = new List<Claim>
        {
            new(PlatformAdminAuthDefaults.TenantIdClaimType, tid ?? TenantId),
            new("iss", issuer ?? Issuer),
            new(JwtRegisteredClaimNames.Sub, "platform-admin-test-user"),
            new("oid", Guid.NewGuid().ToString()),
            new(PlatformAdminAuthDefaults.GroupsClaimType, AdminGroupId),
        };
        if (storeId is { } sid)
            claims.Add(new Claim("StoreId", sid.ToString()));
        if (extraClaims is not null)
            claims.AddRange(extraClaims);

        return WriteUnsignedJwt(claims, issuer ?? Issuer, audience ?? Audience);
    }

    private static string CreateStaffToken(string role, Guid? storeId = null, Claim[]? extraClaims = null)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLowerInvariant()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLowerInvariant()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (storeId is { } sid)
            claims.Add(new Claim("StoreId", sid.ToString()));
        if (extraClaims is not null)
            claims.AddRange(extraClaims);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: StaffAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>
    /// Testing PlatformAdmin scheme uses SignatureValidator(JsonWebToken) like staff —
    /// any HMAC signature works; iss/aud/tid are pinned in OnTokenValidated (A9).
    /// </summary>
    private static string WriteUnsignedJwt(IEnumerable<Claim> claims, string issuer, string audience)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        // Drop duplicate iss claims; JwtSecurityToken sets iss/aud from ctor args.
        var filtered = claims
            .Where(c => c.Type is not "iss" and not JwtRegisteredClaimNames.Iss and not "aud"
                        and not JwtRegisteredClaimNames.Aud)
            .ToList();

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: filtered,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
