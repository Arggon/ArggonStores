using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Npgsql;

namespace ArggonStores.Tests.Retention;

/// <summary>
/// #1143 — StoreOperationalPurgeStates writes only via DEFINER helpers:
/// deny forge INSERT/UPDATE (export/episode/status), setter+audit once, second no-op,
/// concurrent one set/one audit, GUC mismatch, episode re-arm, SuspendedAt-rebind denied,
/// #1140 first-write semantics preserved.
/// </summary>
public class ExportCompletedAtDefiner1143Tests
    : IClassFixture<PostgreSqlDatabaseFixture<ExportCompletedAtDefiner1143Tests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("b1111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherStoreId = Guid.Parse("b2222222-2222-2222-2222-222222222222");
    private const string ActorOid = "dddddddd-dddd-dddd-dddd-dddddddddddd";
    private const string ActorTid = "staff";

    private readonly PostgreSqlDatabaseFixture<ExportCompletedAtDefiner1143Tests> _fixture;

    public ExportCompletedAtDefiner1143Tests(
        PostgreSqlDatabaseFixture<ExportCompletedAtDefiner1143Tests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Export Definer Store", "Calle 1", "ex-definer")
            .WithStore(OtherStoreId, "Other Export Store", "Calle 2", "ex-other")
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(NpgsqlConnection Conn, string Login)> OpenAppAsync()
    {
        var login = "app_ex_" + Guid.NewGuid().ToString("N")[..8];
        const string password = "app-export-fn";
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

        var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            Username = login,
            Password = password,
            Pooling = false,
        };
        var app = new NpgsqlConnection(builder.ConnectionString);
        await app.OpenAsync();
        return (app, login);
    }

    private static async Task BindStoreAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid storeId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT set_config('app.store_id', @storeId, true);", conn, tx);
        cmd.Parameters.AddWithValue("storeId", storeId.ToString("D"));
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<(bool WasSet, Guid? AuditId, DateTime? ExportAt, bool Rearmed)> MarkAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid storeId,
        DateTime suspendedAt,
        DateTime eligibleAt,
        string oid = ActorOid,
        string tid = ActorTid)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT "WasSet", "AuditId", "CompletedAt", "Rearmed"
            FROM public.purge_state_mark_export_completed(
                @storeId, @suspended, @eligible, @oid, @tid, gen_random_uuid());
            """, conn, tx);
        cmd.Parameters.AddWithValue("storeId", storeId);
        cmd.Parameters.AddWithValue("suspended", DateTime.SpecifyKind(suspendedAt, DateTimeKind.Utc));
        cmd.Parameters.AddWithValue("eligible", DateTime.SpecifyKind(eligibleAt, DateTimeKind.Utc));
        cmd.Parameters.AddWithValue("oid", oid);
        cmd.Parameters.AddWithValue("tid", tid);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        var wasSet = reader.GetBoolean(0);
        Guid? auditId = reader.IsDBNull(1) ? null : reader.GetGuid(1);
        DateTime? exportAt = reader.IsDBNull(2) ? null : DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc);
        var rearmed = reader.GetBoolean(3);
        return (wasSet, auditId, exportAt, rearmed);
    }

    [Fact]
    public async Task AppRole_CannotForgeExportCompletedAt_OnInsertOrUpdate()
    {
        var (app, _) = await OpenAppAsync();
        await using (app)
        {
            await AssertDeniedAsync(app, $"""
                INSERT INTO "StoreOperationalPurgeStates"
                    ("StoreId", "SuspendedAt", "PurgeEligibleAt", "ExportCompletedAt",
                     "Status", "CreatedAt", "UpdatedAt")
                VALUES
                    ('{StoreId}', now() - interval '40 days', now() + interval '50 days', now(),
                     0, now(), now());
                """);

            // Seed a row as owner with NULL export, then deny app UPDATE of the column.
            var suspended = DateTime.UtcNow.AddDays(-40);
            var eligible = suspended.AddDays(90);
            await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
            {
                await owner.OpenAsync();
                await using var seed = new NpgsqlCommand(
                    """
                    INSERT INTO "StoreOperationalPurgeStates"
                        ("StoreId", "SuspendedAt", "PurgeEligibleAt", "ExportCompletedAt",
                         "Status", "CreatedAt", "UpdatedAt")
                    VALUES
                        (@storeId, @suspended, @eligible, NULL, 0, now(), now())
                    ON CONFLICT ("StoreId") DO NOTHING;
                    """, owner);
                seed.Parameters.AddWithValue("storeId", StoreId);
                seed.Parameters.AddWithValue("suspended", suspended);
                seed.Parameters.AddWithValue("eligible", eligible);
                await seed.ExecuteNonQueryAsync();
            }

            await AssertDeniedAsync(app, $"""
                UPDATE "StoreOperationalPurgeStates"
                   SET "ExportCompletedAt" = now()
                 WHERE "StoreId" = '{StoreId}';
                """);
            await AssertDeniedAsync(app, $"""
                UPDATE "StoreOperationalPurgeStates"
                   SET "SuspendedAt" = now()
                 WHERE "StoreId" = '{StoreId}';
                """);
            await AssertDeniedAsync(app, $"""
                UPDATE "StoreOperationalPurgeStates"
                   SET "PurgeEligibleAt" = now()
                 WHERE "StoreId" = '{StoreId}';
                """);
            await AssertDeniedAsync(app, $"""
                UPDATE "StoreOperationalPurgeStates"
                   SET "Status" = 0
                 WHERE "StoreId" = '{StoreId}';
                """);
        }
    }

    [Fact]
    public async Task AppRole_CannotInsertPurgeStateRow()
    {
        var (app, _) = await OpenAppAsync();
        await using (app)
        {
            await AssertDeniedAsync(app, $"""
                INSERT INTO "StoreOperationalPurgeStates"
                    ("StoreId", "SuspendedAt", "PurgeEligibleAt", "ExportCompletedAt",
                     "Status", "CreatedAt", "UpdatedAt")
                VALUES
                    ('{StoreId}', now() - interval '40 days', now() + interval '50 days', NULL,
                     0, now(), now());
                """);
        }
    }

    [Fact]
    public async Task AppRole_CannotRebindSuspendedAt_StaleExportStaysInvalid()
    {
        // Reviewer L2 / M1: stale ExportCompletedAt + UPDATE SuspendedAt to current episode
        // must be denied; purge gate stays refused without a DEFINER re-arm + fresh export.
        var episode1 = DateTime.UtcNow.AddDays(-100);
        var eligible1 = episode1.AddDays(90);
        var episode2 = DateTime.UtcNow.AddDays(-5);

        var (app, _) = await OpenAppAsync();
        await using (app)
        {
            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, (NpgsqlTransaction)tx, StoreId);
                var first = await MarkAsync(app, (NpgsqlTransaction)tx, StoreId, episode1, eligible1);
                Assert.True(first.WasSet);
                await tx.CommitAsync();
            }

            var ep2Literal = episode2.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.ffffff") + "+00";
            await AssertDeniedAsync(app, $"""
                UPDATE "StoreOperationalPurgeStates"
                   SET "SuspendedAt" = '{ep2Literal}'
                 WHERE "StoreId" = '{StoreId}';
                """);

            await AssertDeniedAsync(app, $"""
                UPDATE "StoreOperationalPurgeStates"
                   SET "PurgeEligibleAt" = now()
                 WHERE "StoreId" = '{StoreId}';
                """);
        }

        await using var verify = new NpgsqlConnection(_fixture.ConnectionString);
        await verify.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "SuspendedAt", "ExportCompletedAt"
            FROM "StoreOperationalPurgeStates" WHERE "StoreId" = @id;
            """, verify))
        {
            cmd.Parameters.AddWithValue("id", StoreId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            var suspended = DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc);
            Assert.Equal(
                DateTime.SpecifyKind(episode1, DateTimeKind.Utc).ToString("O")[..19],
                suspended.ToString("O")[..19]);
            Assert.False(reader.IsDBNull(1));
            // Episode identity still episode1 — matching against episode2 SuspendedSince fails closed.
            Assert.NotEqual(
                DateTime.SpecifyKind(episode2, DateTimeKind.Utc).ToString("O")[..19],
                suspended.ToString("O")[..19]);
        }
    }

    [Fact]
    public async Task Mark_SetsOnce_WritesOneAudit_SecondCallNoOp()
    {
        var suspended = DateTime.UtcNow.AddDays(-40);
        var eligible = suspended.AddDays(90);
        var (app, _) = await OpenAppAsync();
        await using (app)
        {
            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, (NpgsqlTransaction)tx, StoreId);
                var first = await MarkAsync(app, (NpgsqlTransaction)tx, StoreId, suspended, eligible);
                Assert.True(first.WasSet);
                Assert.NotNull(first.AuditId);
                Assert.NotNull(first.ExportAt);
                Assert.False(first.Rearmed);

                var second = await MarkAsync(app, (NpgsqlTransaction)tx, StoreId, suspended, eligible);
                Assert.False(second.WasSet);
                Assert.Null(second.AuditId);
                Assert.Equal(first.ExportAt, second.ExportAt);
                Assert.False(second.Rearmed);
                await tx.CommitAsync();
            }
        }

        await using var verify = new NpgsqlConnection(_fixture.ConnectionString);
        await verify.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM "PlatformAudits"
             WHERE "Action" = 'retention.operational-purge.export-completed'
               AND "ResourceId" = @storeId;
            """, verify))
        {
            cmd.Parameters.AddWithValue("storeId", StoreId.ToString("D"));
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task ConcurrentMark_ExactlyOneSetsAndOneAudit()
    {
        var suspended = DateTime.UtcNow.AddDays(-35);
        var eligible = suspended.AddDays(90);

        async Task<bool> AttemptAsync()
        {
            var (app, _) = await OpenAppAsync();
            await using (app)
            {
                await using var tx = await app.BeginTransactionAsync();
                await BindStoreAsync(app, (NpgsqlTransaction)tx, StoreId);
                var result = await MarkAsync(app, (NpgsqlTransaction)tx, StoreId, suspended, eligible);
                await tx.CommitAsync();
                return result.WasSet;
            }
        }

        var results = await Task.WhenAll(AttemptAsync(), AttemptAsync());
        Assert.Equal(1, results.Count(x => x));
        Assert.Equal(1, results.Count(x => !x));

        await using var verify = new NpgsqlConnection(_fixture.ConnectionString);
        await verify.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM "PlatformAudits"
             WHERE "Action" = 'retention.operational-purge.export-completed'
               AND "ResourceId" = @storeId;
            """, verify))
        {
            cmd.Parameters.AddWithValue("storeId", StoreId.ToString("D"));
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task MissingOrMismatchedStoreGuc_Rejected()
    {
        var suspended = DateTime.UtcNow.AddDays(-20);
        var eligible = suspended.AddDays(90);
        var (app, _) = await OpenAppAsync();
        await using (app)
        {
            await using (var missing = new NpgsqlCommand(
                """
                SELECT * FROM public.purge_state_mark_export_completed(
                    @storeId, @suspended, @eligible, @oid, @tid, gen_random_uuid());
                """, app))
            {
                missing.Parameters.AddWithValue("storeId", StoreId);
                missing.Parameters.AddWithValue("suspended", suspended);
                missing.Parameters.AddWithValue("eligible", eligible);
                missing.Parameters.AddWithValue("oid", ActorOid);
                missing.Parameters.AddWithValue("tid", ActorTid);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => missing.ExecuteReaderAsync());
                Assert.Equal("22023", ex.SqlState);
                Assert.Contains("Store context", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            }

            await using (var mismatchTx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, (NpgsqlTransaction)mismatchTx, OtherStoreId);
                await using var mismatch = new NpgsqlCommand(
                    """
                    SELECT * FROM public.purge_state_mark_export_completed(
                        @storeId, @suspended, @eligible, @oid, @tid, gen_random_uuid());
                    """, app, (NpgsqlTransaction)mismatchTx);
                mismatch.Parameters.AddWithValue("storeId", StoreId);
                mismatch.Parameters.AddWithValue("suspended", suspended);
                mismatch.Parameters.AddWithValue("eligible", eligible);
                mismatch.Parameters.AddWithValue("oid", ActorOid);
                mismatch.Parameters.AddWithValue("tid", ActorTid);
                var ex = await Assert.ThrowsAsync<PostgresException>(() => mismatch.ExecuteReaderAsync());
                Assert.Equal("22023", ex.SqlState);
                Assert.Contains("mismatch", ex.MessageText, StringComparison.OrdinalIgnoreCase);
                await mismatchTx.RollbackAsync();
            }
        }
    }

    [Fact]
    public async Task NewEpisode_Rearms_ClearsPriorExport_AndSetsFresh()
    {
        var episode1 = DateTime.UtcNow.AddDays(-100);
        var eligible1 = episode1.AddDays(90);
        var episode2 = DateTime.UtcNow.AddDays(-5);
        var eligible2 = episode2.AddDays(90);

        var (app, _) = await OpenAppAsync();
        await using (app)
        {
            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, (NpgsqlTransaction)tx, StoreId);
                var first = await MarkAsync(app, (NpgsqlTransaction)tx, StoreId, episode1, eligible1);
                Assert.True(first.WasSet);
                Assert.False(first.Rearmed);
                await tx.CommitAsync();
            }

            DateTime? priorExport;
            await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
            {
                await owner.OpenAsync();
                await using var cmd = new NpgsqlCommand(
                    """SELECT "ExportCompletedAt" FROM "StoreOperationalPurgeStates" WHERE "StoreId" = @id;""",
                    owner);
                cmd.Parameters.AddWithValue("id", StoreId);
                priorExport = (DateTime?)await cmd.ExecuteScalarAsync();
                Assert.NotNull(priorExport);
            }

            await using (var tx = await app.BeginTransactionAsync())
            {
                await BindStoreAsync(app, (NpgsqlTransaction)tx, StoreId);
                var rearmed = await MarkAsync(app, (NpgsqlTransaction)tx, StoreId, episode2, eligible2);
                Assert.True(rearmed.WasSet);
                Assert.True(rearmed.Rearmed);
                Assert.NotNull(rearmed.ExportAt);
                Assert.True(rearmed.ExportAt > priorExport);
                await tx.CommitAsync();
            }
        }

        await using var verify = new NpgsqlConnection(_fixture.ConnectionString);
        await verify.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "SuspendedAt", "ExportCompletedAt", "Status", "ConsumedAuthorizationId"
            FROM "StoreOperationalPurgeStates" WHERE "StoreId" = @id;
            """, verify))
        {
            cmd.Parameters.AddWithValue("id", StoreId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(
                DateTime.SpecifyKind(episode2, DateTimeKind.Utc).ToString("O")[..19],
                DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc).ToString("O")[..19]);
            Assert.False(reader.IsDBNull(1));
            Assert.Equal((int)OperationalPurgeStatus.Pending, reader.GetInt32(2));
            Assert.True(reader.IsDBNull(3));
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM "PlatformAudits"
             WHERE "Action" = 'retention.operational-purge.export-completed'
               AND "ResourceId" = @storeId;
            """, verify))
        {
            cmd.Parameters.AddWithValue("storeId", StoreId.ToString("D"));
            Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    private static async Task AssertDeniedAsync(NpgsqlConnection conn, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }
}
