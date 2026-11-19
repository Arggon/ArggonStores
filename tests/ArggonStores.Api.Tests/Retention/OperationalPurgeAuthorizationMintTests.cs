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

    [Fact]
    public async Task ReasonOver128_Returns400()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var response = await client.PostAsJsonAsync(
            MintPath(StoreId),
            new CreateOperationalPurgeAuthorizationRequest { Reason = new string('r', 129) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """SELECT count(*) FROM "OperationalPurgeAuthorizations";""", conn);
        Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task EmptyReason_Returns400()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var response = await client.PostAsJsonAsync(
            MintPath(StoreId),
            new CreateOperationalPurgeAuthorizationRequest { Reason = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WriteRateLimit_OnMintRoute_Returns429()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:PlatformAdminWrite:PermitLimit"] = "2",
            ["RateLimiting:PlatformAdminWrite:WindowMinutes"] = "15",
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync(MintPath(StoreId), new { reason = "r1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await client.PostAsJsonAsync(MintPath(StoreId), new { reason = "r2" })).StatusCode);
        var third = await client.PostAsJsonAsync(MintPath(StoreId), new { reason = "r3" });
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.True(third.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task F19_KillSwitchOff_MintReturns404()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["PlatformAdmin:Enabled"] = "false",
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid));

        var response = await client.PostAsJsonAsync(
            MintPath(StoreId),
            new CreateOperationalPurgeAuthorizationRequest { Reason = "ops-ack" });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A2_AdminTokenWithStoreId_RejectedOnMint()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAdminToken(oid: ActorOid, storeId: StoreId));

        var response = await client.PostAsJsonAsync(
            MintPath(StoreId),
            new CreateOperationalPurgeAuthorizationRequest { Reason = "ops-ack" });
        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401/403 for admin+StoreId on mint, got {(int)response.StatusCode}");
    }

    [Fact]
    public async Task AppRole_RawInsert_Denied_AfterHarden()
    {
        // Open as a login that is only in arggon_app (same pattern as AppDbRoleMigrationTests).
        var login = "app_mint_" + Guid.NewGuid().ToString("N")[..8];
        const string password = "app-mint-harden";
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await using var create = new NpgsqlCommand($"""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{login}') THEN
                        CREATE ROLE {login} LOGIN PASSWORD '{password}' IN ROLE arggon_app;
                    END IF;
                END $$;
                """, owner);
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
            {
                Username = login,
                Password = password,
                Pooling = false,
            };
            await using var app = new NpgsqlConnection(builder.ConnectionString);
            await app.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO "OperationalPurgeAuthorizations"
                    ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
                VALUES (gen_random_uuid(), @storeId, gen_random_uuid(), now(), now() + interval '24 hours', 'forged');
                """, app);
            cmd.Parameters.AddWithValue("storeId", StoreId);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }
        finally
        {
            await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
            await owner.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP OWNED BY {login}; DROP ROLE {login};", owner);
            await drop.ExecuteNonQueryAsync();
        }
    }


    [Fact]
    public async Task OwnerInsert_ViolatingExpiresAtCheck_IsRejected()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
            VALUES (
                gen_random_uuid(), @storeId, @approvedBy,
                now(), now() + interval '48 hours', 'too-long-ttl');
            """, conn);
        cmd.Parameters.AddWithValue("storeId", StoreId);
        cmd.Parameters.AddWithValue("approvedBy", Guid.Parse(ActorOid));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    [Fact]
    public async Task OwnerInsert_ViolatingReasonMaxLenCheck_IsRejected()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO "OperationalPurgeAuthorizations"
                ("Id", "StoreId", "ApprovedBy", "ApprovedAt", "ExpiresAt", "Reason")
            VALUES (
                gen_random_uuid(), @storeId, @approvedBy,
                now(), now() + interval '24 hours', @reason);
            """, conn);
        cmd.Parameters.AddWithValue("storeId", StoreId);
        cmd.Parameters.AddWithValue("approvedBy", Guid.Parse(ActorOid));
        cmd.Parameters.AddWithValue("reason", new string('x', 129));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        // varchar(128) rejects first (22001); CHECK is belt if the column is widened later.
        Assert.True(
            ex.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.StringDataRightTruncation,
            $"Expected CHECK or truncation rejection, got {ex.SqlState}");
    }

    [Fact]
    public async Task MintFunction_AsAppRole_Sets24hExpiry_WritesAudit_RejectsLongReason()
    {
        var login = "app_fn_" + Guid.NewGuid().ToString("N")[..8];
        const string password = "app-mint-fn";
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await using var create = new NpgsqlCommand($"""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{login}') THEN
                        CREATE ROLE {login} LOGIN PASSWORD '{password}' IN ROLE arggon_app;
                    END IF;
                END $$;
                """, owner);
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
            {
                Username = login,
                Password = password,
                Pooling = false,
            };
            await using var app = new NpgsqlConnection(builder.ConnectionString);
            await app.OpenAsync();

            // H1: missing app.store_id GUC rejected.
            await using (var missing = new NpgsqlCommand(
                """
                SELECT * FROM public.purge_authorization_mint(
                    @storeId, @reason, @oid, @tid, NULL, NULL, NULL, gen_random_uuid());
                """, app))
            {
                missing.Parameters.AddWithValue("storeId", StoreId);
                missing.Parameters.AddWithValue("reason", "fn-mint");
                missing.Parameters.AddWithValue("oid", ActorOid);
                missing.Parameters.AddWithValue("tid", TenantId);
                var missingEx = await Assert.ThrowsAsync<PostgresException>(() => missing.ExecuteReaderAsync());
                Assert.Equal("22023", missingEx.SqlState);
                Assert.Contains("Store context", missingEx.MessageText, StringComparison.OrdinalIgnoreCase);
            }

            // H1: mismatched GUC rejected (own short transaction; expected error aborts it).
            await using (var mismatchTx = await app.BeginTransactionAsync())
            {
                await using (var mismatchSet = new NpgsqlCommand(
                    "SELECT set_config('app.store_id', @other, true);", app, (NpgsqlTransaction)mismatchTx))
                {
                    mismatchSet.Parameters.AddWithValue("other", OtherStoreId.ToString("D"));
                    await mismatchSet.ExecuteNonQueryAsync();
                }
                await using (var mismatch = new NpgsqlCommand(
                    """
                    SELECT * FROM public.purge_authorization_mint(
                        @storeId, @reason, @oid, @tid, NULL, NULL, NULL, gen_random_uuid());
                    """, app, (NpgsqlTransaction)mismatchTx))
                {
                    mismatch.Parameters.AddWithValue("storeId", StoreId);
                    mismatch.Parameters.AddWithValue("reason", "fn-mint");
                    mismatch.Parameters.AddWithValue("oid", ActorOid);
                    mismatch.Parameters.AddWithValue("tid", TenantId);
                    var mismatchEx = await Assert.ThrowsAsync<PostgresException>(() => mismatch.ExecuteReaderAsync());
                    Assert.Equal("22023", mismatchEx.SqlState);
                    Assert.Contains("mismatch", mismatchEx.MessageText, StringComparison.OrdinalIgnoreCase);
                }
                await mismatchTx.RollbackAsync();
            }

            await using var tx = await app.BeginTransactionAsync();
            await using (var reset = new NpgsqlCommand(
                "SELECT set_config('app.store_id', @storeId, true);", app, (NpgsqlTransaction)tx))
            {
                reset.Parameters.AddWithValue("storeId", StoreId.ToString("D"));
                await reset.ExecuteNonQueryAsync();
            }

            await using (var bad = new NpgsqlCommand(
                """
                SELECT * FROM public.purge_authorization_mint(
                    @storeId, @reason, @oid, @tid, NULL, NULL, NULL, gen_random_uuid());
                """, app, (NpgsqlTransaction)tx))
            {
                bad.Parameters.AddWithValue("storeId", StoreId);
                bad.Parameters.AddWithValue("reason", new string('y', 129));
                bad.Parameters.AddWithValue("oid", ActorOid);
                bad.Parameters.AddWithValue("tid", TenantId);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => bad.ExecuteReaderAsync());
                Assert.Equal("22023", ex.SqlState);
            }

            // Expected 22023 aborted the transaction — open a fresh one for the happy path.
            await tx.RollbackAsync();

            await using var okTx = await app.BeginTransactionAsync();
            await using (var setOk = new NpgsqlCommand(
                "SELECT set_config('app.store_id', @storeId, true);", app, (NpgsqlTransaction)okTx))
            {
                setOk.Parameters.AddWithValue("storeId", StoreId.ToString("D"));
                await setOk.ExecuteNonQueryAsync();
            }

            Guid authId;
            Guid auditId;
            DateTime approvedAt;
            DateTime expiresAt;
            await using (var ok = new NpgsqlCommand(
                """
                SELECT "AuthorizationId", "AuditId", "ApprovedAt", "ExpiresAt", "ApprovedBy"
                FROM public.purge_authorization_mint(
                    @storeId, @reason, @oid, @tid, 1730000000, 'mfa', 'acr', gen_random_uuid());
                """, app, (NpgsqlTransaction)okTx))
            {
                ok.Parameters.AddWithValue("storeId", StoreId);
                ok.Parameters.AddWithValue("reason", "fn-mint");
                ok.Parameters.AddWithValue("oid", ActorOid);
                ok.Parameters.AddWithValue("tid", TenantId);
                await using var reader = await ok.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                authId = reader.GetGuid(0);
                auditId = reader.GetGuid(1);
                approvedAt = reader.GetDateTime(2);
                expiresAt = reader.GetDateTime(3);
                Assert.Equal(Guid.Parse(ActorOid), reader.GetGuid(4));
                Assert.Equal(approvedAt.AddHours(24), expiresAt);
            }

            await okTx.CommitAsync();

            await using var verify = new NpgsqlConnection(_fixture.ConnectionString);
            await verify.OpenAsync();
            await using (var cmd = new NpgsqlCommand(
                """SELECT "Reason", "ExpiresAt" - "ApprovedAt" FROM "OperationalPurgeAuthorizations" WHERE "Id" = @id;""",
                verify))
            {
                cmd.Parameters.AddWithValue("id", authId);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("fn-mint", reader.GetString(0));
                Assert.Equal(TimeSpan.FromHours(24), reader.GetTimeSpan(1));
            }

            await using (var cmd = new NpgsqlCommand(
                """
                SELECT "Action", "ResourceId", "ActorOid"
                FROM "PlatformAudits" WHERE "Id" = @id;
                """, verify))
            {
                cmd.Parameters.AddWithValue("id", auditId);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(PlatformAudit.Actions.OperationalPurgeAuthorize, reader.GetString(0));
                Assert.Equal(authId.ToString("D"), reader.GetString(1));
                Assert.Equal(ActorOid, reader.GetString(2));
            }
        }
        finally
        {
            await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
            await owner.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP OWNED BY {login}; DROP ROLE {login};", owner);
            await drop.ExecuteNonQueryAsync();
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
        bool includeGroup = true,
        Guid? storeId = null)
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
        if (storeId is Guid sid)
            claims.Add(new Claim("StoreId", sid.ToString()));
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
