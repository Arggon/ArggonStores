using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace ArggonStores.Tests.Retention;

/// <summary>
/// #1003b-auth / F20 — PlatformAdmin mint + consume semantics (atomic, StoreId-bound).
/// </summary>
public class OperationalPurgeAuthorizationMintTests
    : IClassFixture<PostgreSqlDatabaseFixture<OperationalPurgeAuthorizationMintTests>>, IAsyncLifetime
{
    private const string TenantId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Audience = "api://arggonstores-platform-admin-test";
    private const string GroupId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private const string StaffAudience = "ArggonStores";
    private static readonly string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
    private static readonly Guid StoreId = Guid.Parse("a1111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherStoreId = Guid.Parse("a2222222-2222-2222-2222-222222222222");
    private static readonly string ActorOid = "cccccccc-cccc-cccc-cccc-cccccccccccc";

    private readonly PostgreSqlDatabaseFixture<OperationalPurgeAuthorizationMintTests> _fixture;
    private IntegrationTestFactory _factory = null!;

    public OperationalPurgeAuthorizationMintTests(
        PostgreSqlDatabaseFixture<OperationalPurgeAuthorizationMintTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        _factory = CreateFactory();
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Purge Auth Store", "Calle 1", "pa-purge-auth")
            .WithStore(OtherStoreId, "Other Store", "Calle 2", "pa-purge-other")
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private IntegrationTestFactory CreateFactory(Dictionary<string, string?>? extra = null)
    {
        var config = new Dictionary<string, string?>
        {
            ["PlatformAdmin:Enabled"] = "true",
            ["PlatformAdmin:TenantId"] = TenantId,
            ["PlatformAdmin:Audience"] = Audience,
            ["PlatformAdmin:GroupId"] = GroupId,
            ["PlatformAdmin:Authority"] = Issuer,
            ["PlatformAdmin:ForbiddenAudiences:0"] = StaffAudience,
            ["PlatformAdmin:AuthenticationContext"] = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext,
            ["PlatformAdmin:AuthFailureLimit"] = "10000",
            ["PlatformAdmin:AuthFailureWindowMinutes"] = "15",
            ["PlatformAdmin:AuthLockoutMinutes"] = "15",
            ["RateLimiting:PlatformAdminWrite:PermitLimit"] = "10000",
            ["RateLimiting:PlatformAdminWrite:WindowMinutes"] = "15",
        };
        if (extra is not null)
        {
            foreach (var (k, v) in extra)
                config[k] = v;
        }
        return new IntegrationTestFactory(_fixture.ConnectionString, extraConfig: config);
    }

    private static string MintPath(Guid storeId) =>
        $"/api/platform-admin/stores/{storeId}/operational-purge-authorizations";

    [Fact]
    public async Task Unauthorized_NoToken_Returns401()
    {
        using var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync(MintPath(StoreId), new { reason = "ops-ack" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NoStepUp_StaleAuthTime_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(
                authTime: DateTime.UtcNow.AddMinutes(-20)));

        var response = await client.PostAsJsonAsync(MintPath(StoreId), new { reason = "ops-ack" });
        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for stale auth_time, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task NonPlatformAdmin_StaffManager_Rejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateStaffToken("Manager", StoreId));

        var response = await client.PostAsJsonAsync(MintPath(StoreId), new { reason = "ops-ack" });
        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for staff token, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task HappyPath_MintsRow_WritesAudit_SameTransaction()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var response = await client.PostAsJsonAsync(
            MintPath(StoreId),
            new CreateOperationalPurgeAuthorizationRequest { Reason = "suspend-export-done" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<OperationalPurgeAuthorizationDto>();
        Assert.NotNull(dto);
        Assert.Equal(StoreId, dto!.StoreId);
        Assert.Equal(Guid.Parse(ActorOid), dto.ApprovedBy);
        Assert.Equal(dto.ApprovedAt.AddHours(24), dto.ExpiresAt);
        Assert.NotEqual(Guid.Empty, dto.Id);
        Assert.NotEqual(Guid.Empty, dto.AuditId);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "StoreId", "ApprovedBy", "Reason", "ConsumedAt", "RunId"
            FROM "OperationalPurgeAuthorizations" WHERE "Id" = @id
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", dto.Id);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(StoreId, reader.GetGuid(0));
            Assert.Equal(Guid.Parse(ActorOid), reader.GetGuid(1));
            Assert.Equal("suspend-export-done", reader.GetString(2));
            Assert.True(reader.IsDBNull(3));
            Assert.True(reader.IsDBNull(4));
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "Action", "ResourceType", "ResourceId", "ActorOid", "ActorTid", "Reason",
                   "AfterJson"::text
            FROM "PlatformAudits" WHERE "Id" = @id
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", dto.AuditId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(PlatformAudit.Actions.OperationalPurgeAuthorize, reader.GetString(0));
            Assert.Equal(PlatformAudit.ResourceTypes.OperationalPurgeAuthorization, reader.GetString(1));
            Assert.Equal(dto.Id.ToString("D"), reader.GetString(2));
            Assert.Equal(ActorOid, reader.GetString(3));
            Assert.Equal(TenantId, reader.GetString(4));
            Assert.Equal("suspend-export-done", reader.GetString(5));
            var afterJson = reader.GetString(6);
            Assert.Contains(dto.Id.ToString("D"), afterJson, StringComparison.Ordinal);
            Assert.DoesNotContain("@", afterJson, StringComparison.Ordinal);
            Assert.DoesNotContain("password", afterJson, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task UnknownStore_Returns404()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var missing = Guid.Parse("a9999999-9999-9999-9999-999999999999");
        var response = await client.PostAsJsonAsync(
            MintPath(missing),
            new CreateOperationalPurgeAuthorizationRequest { Reason = "ops-ack" });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task FindAvailable_Expired_ReturnsNull_ConsumeFails()
    {
        var authId = await SeedAuthorizationAsync(
            StoreId,
            approvedAtUtc: DateTime.UtcNow.AddHours(-25),
            reason: "expired-seed");

        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var repo = scope.ServiceProvider.GetRequiredService<IOperationalPurgeRepository>();
        using (tenant.RunAs(StoreId, "operational-purge-authorization-mint-test"))
        {
            var found = await repo.FindAvailableAuthorizationAsync(StoreId, DateTime.UtcNow);
            Assert.Null(found);
            var consumed = await repo.TryConsumeAuthorizationAsync(
                authId, StoreId, Guid.NewGuid(), DateTime.UtcNow);
            Assert.False(consumed);
        }
    }

    [Fact]
    public async Task AlreadyConsumed_SecondConsumeFails()
    {
        var authId = await SeedAuthorizationAsync(StoreId, DateTime.UtcNow, "once");
        var run1 = Guid.NewGuid();
        var run2 = Guid.NewGuid();

        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var repo = scope.ServiceProvider.GetRequiredService<IOperationalPurgeRepository>();
        using (tenant.RunAs(StoreId, "operational-purge-authorization-mint-test"))
        {
            Assert.True(await repo.TryConsumeAuthorizationAsync(authId, StoreId, run1, DateTime.UtcNow));
            Assert.False(await repo.TryConsumeAuthorizationAsync(authId, StoreId, run2, DateTime.UtcNow));
        }
    }

    [Fact]
    public async Task ConcurrentDoubleConsume_ExactlyOneWins()
    {
        var authId = await SeedAuthorizationAsync(StoreId, DateTime.UtcNow, "race");
        var runA = Guid.NewGuid();
        var runB = Guid.NewGuid();

        async Task<bool> AttemptAsync(Guid runId)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var repo = scope.ServiceProvider.GetRequiredService<IOperationalPurgeRepository>();
            using (tenant.RunAs(StoreId, "operational-purge-authorization-mint-test"))
            {
                return await repo.TryConsumeAuthorizationAsync(authId, StoreId, runId, DateTime.UtcNow);
            }
        }

        var results = await Task.WhenAll(AttemptAsync(runA), AttemptAsync(runB));
        Assert.Equal(1, results.Count(x => x));
        Assert.Equal(1, results.Count(x => !x));

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT "RunId" FROM "OperationalPurgeAuthorizations" WHERE "Id" = @id""", conn);
        cmd.Parameters.AddWithValue("id", authId);
        var winner = (Guid)(await cmd.ExecuteScalarAsync())!;
        Assert.True(winner == runA || winner == runB);
    }

    [Fact]
    public async Task WrongStore_FindAndConsumeFail()
    {
        var authId = await SeedAuthorizationAsync(StoreId, DateTime.UtcNow, "store-a-only");

        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var repo = scope.ServiceProvider.GetRequiredService<IOperationalPurgeRepository>();
        using (tenant.RunAs(OtherStoreId, "operational-purge-authorization-mint-test"))
        {
            Assert.Null(await repo.FindAvailableAuthorizationAsync(OtherStoreId, DateTime.UtcNow));
            Assert.False(await repo.TryConsumeAuthorizationAsync(
                authId, OtherStoreId, Guid.NewGuid(), DateTime.UtcNow));
        }

        using (tenant.RunAs(StoreId, "operational-purge-authorization-mint-test"))
        {
            var found = await repo.FindAvailableAuthorizationAsync(StoreId, DateTime.UtcNow);
            Assert.NotNull(found);
            Assert.Equal(authId, found!.Id);
        }
    }

    private async Task<Guid> SeedAuthorizationAsync(Guid storeId, DateTime approvedAtUtc, string reason)
    {
        // Owner connection — bypasses app-role path for fixture setup of edge cases.
        var auth = OperationalPurgeAuthorization.Create(
            storeId,
            Guid.Parse(ActorOid),
            approvedAtUtc,
            reason);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
            VALUES (@id, @storeId, @approvedBy, @approvedAt, @expiresAt, @reason)
            """, conn);
        cmd.Parameters.AddWithValue("id", auth.Id);
        cmd.Parameters.AddWithValue("storeId", auth.StoreId);
        cmd.Parameters.AddWithValue("approvedBy", auth.ApprovedBy);
        cmd.Parameters.AddWithValue("approvedAt", auth.ApprovedAt);
        cmd.Parameters.AddWithValue("expiresAt", auth.ExpiresAt);
        cmd.Parameters.AddWithValue("reason", auth.Reason);
        await cmd.ExecuteNonQueryAsync();
        return auth.Id;
    }

    private static string CreateAdminToken(
        string? oid = null,
        DateTime? authTime = null,
        bool includeMfaAmr = true,
        bool includeAcr = true,
        bool includeAuthTime = true,
        bool includeGroup = true)
    {
        var now = DateTime.UtcNow;
        var nbf = now.AddMinutes(-1);
        var at = authTime ?? nbf;
        var claims = new List<Claim>
        {
            new(PlatformAdminAuthDefaults.TenantIdClaimType, TenantId),
            new(JwtRegisteredClaimNames.Sub, "platform-admin-purge-auth"),
            new("oid", oid ?? ActorOid),
            new(JwtRegisteredClaimNames.Iat, Epoch(nbf), ClaimValueTypes.Integer64),
        };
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

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PlatformAdminAuthDefaults.TestingHmacKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: nbf,
            expires: now.AddMinutes(10),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string CreateStaffToken(string role, Guid storeId)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLowerInvariant()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLowerInvariant()}"),
            new("StoreId", storeId.ToString()),
        };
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

    private static string Epoch(DateTime utc) =>
        ((long)(utc.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds).ToString();
}
