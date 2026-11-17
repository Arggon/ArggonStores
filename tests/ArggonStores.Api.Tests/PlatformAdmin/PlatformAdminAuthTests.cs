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
/// #1093 S1/S3 arch tests A1–A5, A8, A9 + F6 lifetime / overage / group deny against the stub surface.
/// Tokens are HMAC-signed with <see cref="PlatformAdminAuthDefaults.TestingHmacKey"/> so the
/// Testing host exercises real signature + lifetime validation (Security P2).
/// </summary>
public class PlatformAdminAuthTests : IClassFixture<PostgreSqlDatabaseFixture<PlatformAdminAuthTests>>, IAsyncLifetime
{
    private const string TenantId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Audience = "api://arggonstores-platform-admin-test";
    private const string GroupId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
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
        _factory = _fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["PlatformAdmin:Enabled"] = "true",
                ["PlatformAdmin:TenantId"] = TenantId,
                ["PlatformAdmin:Audience"] = Audience,
                ["PlatformAdmin:GroupId"] = GroupId,
                ["PlatformAdmin:Authority"] = Issuer,
                ["PlatformAdmin:ForbiddenAudiences:0"] = StaffAudience,
                ["PlatformAdmin:ForbiddenAuthorizedParties:0"] = "staff-client-id",
                ["PlatformAdmin:AuthenticationContext"] = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext,
            }));
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "PA Store", "Calle 1", "pa-auth-store")
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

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
                extraClaims: [new Claim(PlatformAdminAuthDefaults.GroupsClaimType, GroupId)]));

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
    public async Task F6_ExpiredAdminToken_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-20),
                issuedAt: now.AddMinutes(-20),
                expires: now.AddMinutes(-5)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_LongLivedTwoHourToken_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddHours(2)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_IssuedAtOlderThan15Minutes_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-20),
                issuedAt: now.AddMinutes(-20),
                expires: now.AddMinutes(5)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task M4_GroupsOverageWithoutGroupsMatch_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeGroup: false,
                extraClaims:
                [
                    new Claim("_claim_names", "{\"groups\":\"src1\"}"),
                    new Claim("hasgroups", "true"),
                ]));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for groups overage, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task Group_MissingGroupsClaim_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(includeGroup: false));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for missing groups, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task Group_WrongGroupId_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeGroup: false,
                extraClaims: [new Claim(PlatformAdminAuthDefaults.GroupsClaimType, "cccccccc-cccc-cccc-cccc-cccccccccccc")]));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for wrong group, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task F6_FutureIssuedAt_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(14),
                expires: now.AddMinutes(29)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_FutureIssuedAtFarFuture_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        var iat = now.AddDays(100);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: iat,
                expires: iat.AddMinutes(14)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_MissingIssuedAt_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeIat: false,
                notBefore: now.AddMinutes(-1),
                expires: now.AddMinutes(10)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_NotBeforeAfterIssuedAt_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // nbf still in the past relative to now, but after iat (inconsistent shape).
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-2),
                issuedAt: now.AddMinutes(-10),
                expires: now.AddMinutes(5)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_FutureNotBeforeOnly_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // Valid iat in the past; nbf alone is in the future beyond ClockSkew.
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(5),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_ExpMinusNbfOver15Minutes_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // Fresh iat; ancient nbf so (exp − nbf) > 15m while (exp − iat) stays short.
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddHours(-2),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10)));

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task F6_AlgNoneUnsignedToken_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAlgNoneAdminToken());

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }


    [Fact]
    public async Task A5_StaleAuthTime_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10),
                authTime: now.AddMinutes(-20)));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for stale auth_time, got {(int)response.StatusCode}");
    }


    [Fact]
    public async Task A5_FutureAuthTime_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // Fresh iat/exp + valid MFA; auth_time alone is in the future beyond ClockSkew (F5).
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10),
                authTime: now.AddMinutes(10),
                includeMfaAmr: true,
                includeAcr: true));

        var write = await client.PostAsync("/api/platform-admin/step-up-check", content: null);
        Assert.True(
            write.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for future auth_time on write, got {(int)write.StatusCode}");

        var ping = await client.GetAsync("/api/platform-admin/ping");
        Assert.True(
            ping.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for future auth_time on ping, got {(int)ping.StatusCode}");
    }


    [Fact]
    public async Task A5_AuthTimeExactly15Minutes_Accepted()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // Exactly MaxStepUpAge: still inside MaxStepUpAge + ClockSkew → accept.
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10),
                authTime: now.AddMinutes(-15),
                includeMfaAmr: true,
                includeAcr: true));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A5_AuthTime15mPlus1s_StillInsideSkew_Accepted()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // 15m+1s is still within MaxStepUpAge + ClockSkew(30s) — Security note on skew semantics.
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10),
                authTime: now.AddMinutes(-15).AddSeconds(-1),
                includeMfaAmr: true,
                includeAcr: true));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A5_AuthTimeJustPast15mPlusSkew_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        // First reject beyond MaxStepUpAge + ClockSkew: 15m + 31s.
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-1),
                issuedAt: now.AddMinutes(-1),
                expires: now.AddMinutes(10),
                authTime: now.AddMinutes(-15).AddSeconds(-31),
                includeMfaAmr: true,
                includeAcr: true));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for auth_time beyond 15m+skew, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A5_WrongAcrWithoutMfa_Rejected()
    {
        using var client = _factory.CreateClient();
        // Present-but-wrong acrs + non-MFA amr (pwd) — neither path satisfies F5 OR (Security P2-1).
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeMfaAmr: false,
                includeAcr: false,
                extraClaims:
                [
                    new Claim(PlatformAdminAuthDefaults.AcrsClaimType, "c1:not-the-configured-value"),
                    new Claim(PlatformAdminAuthDefaults.AmrClaimType, "pwd"),
                ]));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for wrong ACR + non-MFA amr, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A5_NonMfaAmrWithoutAcr_Rejected()
    {
        using var client = _factory.CreateClient();
        // amr=pwd is not an accepted MFA method; no matching ACR → reject (Security P2-1).
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeMfaAmr: false,
                includeAcr: false,
                extraClaims: [new Claim(PlatformAdminAuthDefaults.AmrClaimType, "pwd")]));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for non-MFA amr without ACR, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A5_ValidAcrWithoutMfaAmr_Accepted()
    {
        // ADR-0010 F5 / Security #1108: MFA amr OR matching ACR (not AND). Valid ACR alone succeeds.
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeMfaAmr: false,
                includeAcr: true));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A5_MissingAmrAndAcr_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeMfaAmr: false,
                includeAcr: false));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for missing MFA/ACR, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A5_MissingAuthTime_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(includeAuthTime: false));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for missing auth_time, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task A5_ExpiredToken_Rejected()
    {
        using var client = _factory.CreateClient();
        var now = DateTime.UtcNow;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                notBefore: now.AddMinutes(-20),
                issuedAt: now.AddMinutes(-20),
                expires: now.AddMinutes(-5),
                authTime: now.AddMinutes(-10)));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A5_RecentStepUpWithAmrOnly_Accepted()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeMfaAmr: true,
                includeAcr: false));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A5_RecentStepUpWithAcrOnly_Accepted()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                includeMfaAmr: false,
                includeAcr: true));

        var response = await client.PostAsync("/api/platform-admin/step-up-check", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A5_RecentStepUp_OnPing_Returns200()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken());

        var response = await client.GetAsync("/api/platform-admin/ping");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
                ["PlatformAdmin:GroupId"] = GroupId,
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
        Claim[]? extraClaims = null,
        bool includeGroup = true,
        bool includeIat = true,
        bool includeAuthTime = true,
        bool includeMfaAmr = true,
        bool includeAcr = true,
        DateTime? notBefore = null,
        DateTime? issuedAt = null,
        DateTime? expires = null,
        DateTime? authTime = null)
    {
        var now = DateTime.UtcNow;
        var nbf = notBefore ?? now.AddMinutes(-1);
        var iat = issuedAt ?? nbf;
        var exp = expires ?? now.AddMinutes(10);
        var at = authTime ?? iat;

        var claims = new List<Claim>
        {
            new(PlatformAdminAuthDefaults.TenantIdClaimType, tid ?? TenantId),
            new(JwtRegisteredClaimNames.Sub, "platform-admin-test-user"),
            new("oid", Guid.NewGuid().ToString()),
        };
        if (includeIat)
            claims.Add(new Claim(JwtRegisteredClaimNames.Iat, Epoch(iat), ClaimValueTypes.Integer64));
        if (includeAuthTime)
            claims.Add(new Claim(PlatformAdminAuthDefaults.AuthTimeClaimType, Epoch(at), ClaimValueTypes.Integer64));
        if (includeMfaAmr)
            claims.Add(new Claim(PlatformAdminAuthDefaults.AmrClaimType, "mfa"));
        if (includeAcr)
            claims.Add(new Claim(
                PlatformAdminAuthDefaults.AcrsClaimType,
                PlatformAdminAuthDefaults.PlaceholderAuthenticationContext));
        if (includeGroup)
            claims.Add(new Claim(PlatformAdminAuthDefaults.GroupsClaimType, GroupId));
        if (storeId is { } sid)
            claims.Add(new Claim("StoreId", sid.ToString()));
        if (extraClaims is not null)
            claims.AddRange(extraClaims);

        return WriteAdminJwt(claims, issuer ?? Issuer, audience ?? Audience, nbf, exp, includeIat, iat);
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

    private static string WriteAdminJwt(
        IEnumerable<Claim> claims,
        string issuer,
        string audience,
        DateTime notBefore,
        DateTime expires,
        bool includeIat = true,
        DateTime? issuedAt = null)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PlatformAdminAuthDefaults.TestingHmacKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var filtered = claims
            .Where(c => c.Type is not "iss" and not JwtRegisteredClaimNames.Iss and not "aud"
                        and not JwtRegisteredClaimNames.Aud
                        and not JwtRegisteredClaimNames.Iat and not "iat")
            .ToList();

        if (includeIat)
        {
            var iat = issuedAt ?? notBefore;
            filtered.Add(new Claim(JwtRegisteredClaimNames.Iat, Epoch(iat), ClaimValueTypes.Integer64));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: filtered,
            notBefore: notBefore,
            expires: expires,
            signingCredentials: creds);

        // JwtSecurityToken may auto-stamp iat; strip it when the test needs missing-iat fail-closed.
        if (!includeIat)
            token.Payload.Remove(JwtRegisteredClaimNames.Iat);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>Unsigned JWT with <c>alg:none</c> (Security P3 — must be rejected on real validation path).</summary>
    private static string CreateAlgNoneAdminToken()
    {
        var now = DateTime.UtcNow;
        var headerJson = """{"alg":"none","typ":"JWT"}""";
        var payload = new Dictionary<string, object>
        {
            ["tid"] = TenantId,
            ["iss"] = Issuer,
            ["aud"] = Audience,
            ["sub"] = "platform-admin-test-user",
            ["oid"] = Guid.NewGuid().ToString(),
            ["groups"] = GroupId,
            ["auth_time"] = EpochLong(now.AddMinutes(-1)),
            ["amr"] = "mfa",
            ["acrs"] = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext,
            ["iat"] = EpochLong(now.AddMinutes(-1)),
            ["nbf"] = EpochLong(now.AddMinutes(-1)),
            ["exp"] = EpochLong(now.AddMinutes(10)),
        };
        var payloadJson = System.Text.Json.JsonSerializer.Serialize(payload);
        return $"{Base64Url(headerJson)}.{Base64Url(payloadJson)}.";
    }

    private static long EpochLong(DateTime utc) =>
        (long)(utc.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds;

    private static string Base64Url(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string Epoch(DateTime utc) =>
        ((long)(utc.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds).ToString();
}
