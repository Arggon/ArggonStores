using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>
/// #1093 S4 — A6/A7, catalog edit + audit, F15 rate-limit / lockout smoke.
/// </summary>
public class PlatformAdminS4Tests : IClassFixture<PostgreSqlDatabaseFixture<PlatformAdminS4Tests>>, IAsyncLifetime
{
    private const string TenantId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Audience = "api://arggonstores-platform-admin-test";
    private const string GroupId = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private static readonly string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
    private static readonly Guid StoreId = Guid.Parse("92222222-2222-2222-2222-222222222222");
    private static readonly Guid PlatformProductId = Guid.Parse("93333333-3333-3333-3333-333333333333");
    private static readonly Guid CategoryId = Guid.Parse("94444444-4444-4444-4444-444444444444");
    private static readonly string ActorOid = "cccccccc-cccc-cccc-cccc-cccccccccccc";

    private readonly PostgreSqlDatabaseFixture<PlatformAdminS4Tests> _fixture;
    private IntegrationTestFactory _factory = null!;

    public PlatformAdminS4Tests(PostgreSqlDatabaseFixture<PlatformAdminS4Tests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        _factory = CreateFactory();
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "S4 Store", "Calle 1", "pa-s4-store")
            .WithCategory(CategoryId, "S4 Cat")
            .WithProduct(PlatformProductId, "s4-barcode-001", "S4 Platform Product", UnitType.Unit, 0.21m, CategoryId, true)
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
    }

    private IntegrationTestFactory CreateFactory(Dictionary<string, string?>? extra = null)
    {
        var config = new Dictionary<string, string?>
        {
            ["PlatformAdmin:Enabled"] = "true",
            ["PlatformAdmin:TenantId"] = TenantId,
            ["PlatformAdmin:Audience"] = Audience,
            ["PlatformAdmin:GroupId"] = GroupId,
            ["PlatformAdmin:Authority"] = Issuer,
            ["PlatformAdmin:ForbiddenAudiences:0"] = "ArggonStores",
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

    [Fact]
    public async Task A6_CatalogEdit_WritesOneInsertOnlyAuditRow_WithoutSecretsOrPii()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var body = new UpdatePlatformProductRequest
        {
            Barcode = "s4-barcode-001",
            Name = "S4 Platform Product Renamed",
            Description = "catalog-only",
            UnitType = "Unit",
            TaxRate = 0.21m,
            CategoryId = CategoryId,
            Reason = "fix spelling of platform catalog name",
        };

        var response = await client.PutAsJsonAsync($"/api/platform-admin/products/{PlatformProductId}", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<PlatformProductDto>();
        Assert.NotNull(dto);
        Assert.Equal("S4 Platform Product Renamed", dto!.Name);
        Assert.NotEqual(Guid.Empty, dto.AuditId);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "ActorOid", "ActorTid", "Action", "ResourceType", "ResourceId", "Reason",
                   "BeforeJson"::text, "AfterJson"::text, "AmrSummary", "AcrsSummary"
            FROM "PlatformAudits" WHERE "Id" = @id
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", dto.AuditId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(ActorOid, reader.GetString(0));
            Assert.Equal(TenantId, reader.GetString(1)); // ActorTid (Security P2-1)
            Assert.Equal(PlatformAudit.Actions.CatalogProductUpdate, reader.GetString(2));
            Assert.Equal(PlatformAudit.ResourceTypes.Product, reader.GetString(3));
            Assert.Equal(PlatformProductId.ToString("D"), reader.GetString(4));
            Assert.Equal("fix spelling of platform catalog name", reader.GetString(5));
            var beforeJson = reader.GetString(6);
            var afterJson = reader.GetString(7);
            Assert.Contains("S4 Platform Product", beforeJson, StringComparison.Ordinal);
            Assert.Contains("S4 Platform Product Renamed", afterJson, StringComparison.Ordinal);
            Assert.DoesNotContain("@", beforeJson + afterJson, StringComparison.Ordinal);
            Assert.DoesNotContain("password", beforeJson + afterJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret", beforeJson + afterJson, StringComparison.OrdinalIgnoreCase);
            Assert.False(reader.IsDBNull(8)); // amr
            Assert.False(reader.IsDBNull(9)); // acrs
        }

        // Append-only: UPDATE/DELETE fail under the connection role (trigger).
        var updateEx = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(
                """UPDATE "PlatformAudits" SET "Reason" = 'tamper' WHERE "Id" = @id;""", conn);
            cmd.Parameters.AddWithValue("id", dto.AuditId);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Contains("append-only", updateEx.MessageText, StringComparison.OrdinalIgnoreCase);

        var deleteEx = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(
                """DELETE FROM "PlatformAudits" WHERE "Id" = @id;""", conn);
            cmd.Parameters.AddWithValue("id", dto.AuditId);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Contains("append-only", deleteEx.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A6_StoreOwnedProduct_RejectedWith403()
    {
        var storeProductId = Guid.Parse("95555555-5555-5555-5555-555555555555");
        await new TestDataBuilder()
            .WithProduct(storeProductId, "s4-store-owned", "Store Owned", UnitType.Unit, 0.21m, CategoryId, true, ownerStoreId: StoreId)
            .WithStoreProduct(StoreId, storeProductId)
            .SaveAsync(_fixture.ConnectionString);

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var body = new UpdatePlatformProductRequest
        {
            Barcode = "s4-store-owned",
            Name = "Nope",
            UnitType = "Unit",
            TaxRate = 0.21m,
            CategoryId = CategoryId,
            Reason = "should not work",
        };

        var response = await client.PutAsJsonAsync($"/api/platform-admin/products/{storeProductId}", body);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/stores")]
    [InlineData("/api/customers")]
    [InlineData("/api/sales")]
    [InlineData("/api/billing/subscription")]
    [InlineData("/api/cash")]
    public async Task A7_AdminToken_OnSensitiveStoreRoutes_Returns403(string path)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A7_AdminToken_OnStoreSettingsFiscalCuit_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var response = await client.GetAsync($"/api/stores/{StoreId}/settings");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A7_AdminToken_OnInventoryAndPrice_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var inventory = await client.GetAsync($"/api/stores/{StoreId}/inventory");
        Assert.Equal(HttpStatusCode.Forbidden, inventory.StatusCode);

        var price = await client.PutAsJsonAsync(
            $"/api/stores/{StoreId}/products/{PlatformProductId}/price",
            new { price = 9.99m });
        Assert.Equal(HttpStatusCode.Forbidden, price.StatusCode);
    }

    [Fact]
    public async Task F15_PlatformAdminWrite_RateLimit_Returns429()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:PlatformAdminWrite:PermitLimit"] = "2",
            ["RateLimiting:PlatformAdminWrite:WindowMinutes"] = "15",
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/platform-admin/step-up-check", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/platform-admin/step-up-check", content: null)).StatusCode);
        var third = await client.PostAsync("/api/platform-admin/step-up-check", content: null);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Fact]
    public async Task F15_AuthLockout_CountsOnlyAuthFailures_AndNeverBlocksValidToken()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["PlatformAdmin:AuthFailureLimit"] = "3",
            ["PlatformAdmin:AuthFailureWindowMinutes"] = "15",
            ["PlatformAdmin:AuthLockoutMinutes"] = "15",
        });
        using var client = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");
            var failed = await client.GetAsync("/api/platform-admin/ping");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        // Security P2-3 — validated admin token must succeed even after IP lockout trip.
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));
        var ok = await client.GetAsync("/api/platform-admin/ping");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        // Successful auth lifts lockout; fresh junk still gets 401 (not sticky 429 from prior trip).
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "still-not-a-valid-jwt");
        var afterLift = await client.GetAsync("/api/platform-admin/ping");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLift.StatusCode);
    }


    [Fact]
    public async Task F15_AuthLockout_FurtherBadAttemptFromLockedIp_Returns429()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["PlatformAdmin:AuthFailureLimit"] = "3",
            ["PlatformAdmin:AuthFailureWindowMinutes"] = "15",
            ["PlatformAdmin:AuthLockoutMinutes"] = "15",
        });
        using var client = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");
            var failed = await client.GetAsync("/api/platform-admin/ping");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        // Security optional — once the IP is locked, another bad attempt is 429 (not another 401).
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "still-not-a-valid-jwt");
        var locked = await client.GetAsync("/api/platform-admin/ping");
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
    }

    [Fact]
    public async Task A6_CatalogEdit_RollsBackProductAndAudit_OnUniqueBarcodeConflict()
    {
        var otherId = Guid.Parse("95555555-5555-5555-5555-555555555551");
        await new TestDataBuilder()
            .WithProduct(otherId, "s4-barcode-taken", "Other Platform Product", UnitType.Unit, 0.21m, CategoryId, true)
            .SaveAsync(_fixture.ConnectionString);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var nameCmd = new NpgsqlCommand(
            """SELECT "Name" FROM "Products" WHERE "Id" = @id""", conn))
        {
            nameCmd.Parameters.AddWithValue("id", PlatformProductId);
            var beforeName = (string)(await nameCmd.ExecuteScalarAsync())!;
            Assert.Equal("S4 Platform Product", beforeName);
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var body = new UpdatePlatformProductRequest
        {
            Barcode = "s4-barcode-taken", // conflicts with otherId
            Name = "Should Roll Back",
            Description = "atomic",
            UnitType = "Unit",
            TaxRate = 0.21m,
            CategoryId = CategoryId,
            Reason = "force unique barcode conflict for atomicity",
        };

        // Exception path: typed conflict wraps the unique violation (23505); not exposed over HTTP.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<IPlatformCatalogService>();
            var actor = new PlatformAuditActor
            {
                ActorOid = ActorOid,
                ActorTid = TenantId,
                AuthTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                AmrSummary = "mfa",
                AcrsSummary = PlatformAdminAuthDefaults.PlaceholderAuthenticationContext,
                CorrelationId = Guid.NewGuid(),
            };
            var conflict = await Assert.ThrowsAsync<PlatformCatalogConflictException>(
                () => catalog.UpdatePlatformProductAsync(PlatformProductId, body, actor));
            Assert.Equal(PlatformCatalogConflictException.UniqueViolationSqlState, conflict.SqlState);
            var postgres = Assert.IsType<PostgresException>(conflict.GetBaseException());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        }

        var response = await client.PutAsJsonAsync($"/api/platform-admin/products/{PlatformProductId}", body);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var payload = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("23505", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("IX_", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("Barcode", payload, StringComparison.Ordinal);
        Assert.Contains("Intentá", payload, StringComparison.Ordinal);

        await using (var nameCmd = new NpgsqlCommand(
            """SELECT "Name", "Barcode" FROM "Products" WHERE "Id" = @id""", conn))
        {
            nameCmd.Parameters.AddWithValue("id", PlatformProductId);
            await using var reader = await nameCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("S4 Platform Product", reader.GetString(0));
            Assert.Equal("s4-barcode-001", reader.GetString(1));
        }

        await using (var auditCmd = new NpgsqlCommand(
            """SELECT count(*) FROM "PlatformAudits" WHERE "ResourceId" = @id""", conn))
        {
            auditCmd.Parameters.AddWithValue("id", PlatformProductId.ToString("D"));
            var count = (long)(await auditCmd.ExecuteScalarAsync())!;
            Assert.Equal(0, count);
        }
    }

    private static string CreateAdminToken(string? oid = null)
    {
        var now = DateTime.UtcNow;
        var nbf = now.AddMinutes(-1);
        var claims = new List<Claim>
        {
            new(PlatformAdminAuthDefaults.TenantIdClaimType, TenantId),
            new(JwtRegisteredClaimNames.Sub, "platform-admin-s4-user"),
            new("oid", oid ?? ActorOid),
            new(JwtRegisteredClaimNames.Iat, Epoch(nbf), ClaimValueTypes.Integer64),
            new(PlatformAdminAuthDefaults.AuthTimeClaimType, Epoch(nbf), ClaimValueTypes.Integer64),
            new(PlatformAdminAuthDefaults.AmrClaimType, "mfa"),
            new(PlatformAdminAuthDefaults.AcrsClaimType, PlatformAdminAuthDefaults.PlaceholderAuthenticationContext),
            new(PlatformAdminAuthDefaults.GroupsClaimType, GroupId),
        };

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

    private static string Epoch(DateTime utc) =>
        ((long)(utc.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds).ToString();
}
