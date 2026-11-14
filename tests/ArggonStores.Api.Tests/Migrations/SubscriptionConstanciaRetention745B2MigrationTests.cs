using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// DB coverage for #745 B2 retention: ART DELETE, ClearHold same-txn, DEFINER audit, app-role (Architect M3/M5).
/// </summary>
[RequiresUnmigratedDatabase]
public class SubscriptionConstanciaRetention745B2MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<SubscriptionConstanciaRetention745B2MigrationTests>>
{
    private const string AppPassword = "app-745-retention";

    private readonly PostgreSqlDatabaseFixture<SubscriptionConstanciaRetention745B2MigrationTests> _fixture;

    public SubscriptionConstanciaRetention745B2MigrationTests(
        PostgreSqlDatabaseFixture<SubscriptionConstanciaRetention745B2MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task TriggersCheckAndDefiner_Exist()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_trigger
            WHERE NOT tgisinternal AND tgname IN (
                'trg_subscription_constancia_retention_freeze',
                'trg_subscription_constancia_retention_delete_guard',
                'trg_subscription_constancia_retention_block_truncate',
                'trg_subscription_constancia_retention_audit');
            """,
            conn))
        {
            Assert.Equal(4L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_constraintdef(c.oid)
            FROM pg_constraint c
            JOIN pg_class t ON t.oid = c.conrelid
            WHERE t.relname = 'SubscriptionConstancias'
              AND c.conname = 'CK_SubscriptionConstancias_RetainUntil_GeCreatedArt';
            """,
            conn))
        {
            var def = (string?)await cmd.ExecuteScalarAsync();
            Assert.NotNull(def);
            Assert.Contains("5 years", def, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("America/Argentina/Buenos_Aires", def, StringComparison.Ordinal);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname IN (
                  'subscription_constancia_release_legal_hold',
                  'subscription_constancia_retention_audit')
              AND p.prosecdef;
            """,
            conn))
        {
            Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_functiondef(p.oid)
            FROM pg_proc p
            WHERE p.proname = 'subscription_constancia_retention_delete_guard';
            """,
            conn))
        {
            var def = (string)(await cmd.ExecuteScalarAsync())!;
            Assert.Contains("America/Argentina/Buenos_Aires", def, StringComparison.Ordinal);
            Assert.Contains("StoreId", def, StringComparison.Ordinal);
            Assert.DoesNotContain("CURRENT_DATE", def, StringComparison.Ordinal);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT a.atttypid::regtype::text
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            WHERE c.relname = 'SubscriptionConstanciaRetentionEvents'
              AND a.attname = 'CreatedXactId'
              AND NOT a.attisdropped;
            """,
            conn))
        {
            Assert.Equal("xid8", (string)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_functiondef(p.oid)
            FROM pg_proc p
            WHERE p.proname = 'subscription_constancia_retention_freeze';
            """,
            conn))
        {
            var def = (string)(await cmd.ExecuteScalarAsync())!;
            Assert.Contains("CreatedXactId", def, StringComparison.Ordinal);
            Assert.Contains("pg_current_xact_id()", def, StringComparison.Ordinal);
            Assert.DoesNotContain("xmin = pg_current_xact_id()", def, StringComparison.Ordinal);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_functiondef(p.oid)
            FROM pg_proc p
            WHERE p.proname = 'SubscriptionConstanciaRetentionEvents_guard';
            """,
            conn))
        {
            var def = (string)(await cmd.ExecuteScalarAsync())!;
            Assert.Contains("""NEW."CreatedXactId" := pg_current_xact_id()""", def, StringComparison.Ordinal);
        }

        // #1196: DEFINER owners match purge_authorization_mint (no table-owner fallback);
        // NOLOGIN unless bootstrap superuser (check-app-role). Same pin for attempts purge.
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT bool_and(
                       pg_get_userbyid(p.proowner) = (
                           SELECT pg_get_userbyid(m.proowner)
                           FROM pg_proc m
                           WHERE m.pronamespace = 'public'::regnamespace
                             AND m.prosecdef
                             AND m.proname = 'purge_authorization_mint'
                           LIMIT 1)
                       AND pg_get_userbyid(p.proowner) <> 'arggon_app'
                       AND (NOT r.rolcanlogin OR r.rolsuper))
            FROM pg_proc p
            JOIN pg_roles r ON r.oid = p.proowner
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.prosecdef
              AND p.proname IN (
                  'subscription_constancia_release_legal_hold',
                  'subscription_constancia_retention_audit',
                  'platform_subscription_invoice_attempts_purge_expired',
                  'platform_subscription_credit_note_attempts_purge_expired');
            """,
            conn))
        {
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }

        // #1195: post-rollout contract dropped the insert-fill trigger + function.
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_trigger
            WHERE NOT tgisinternal
              AND tgname = 'trg_subscription_constancia_retention_insert_fill';
            """,
            conn))
        {
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_proc
            WHERE pronamespace = 'public'::regnamespace
              AND proname = 'subscription_constancia_retention_insert_fill';
            """,
            conn))
        {
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // Architect H10: PUBLIC lacks CREATE; migrator (current_user) still has CREATE.
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT NOT EXISTS (
                       SELECT 1
                       FROM pg_namespace n
                       CROSS JOIN LATERAL aclexplode(coalesce(n.nspacl, acldefault('n', n.nspowner))) a
                       WHERE n.nspname = 'public'
                         AND a.grantee = 0
                         AND a.privilege_type = 'CREATE')
                   AND has_schema_privilege(current_user, 'public', 'CREATE');
            """,
            conn))
        {
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task DeleteTruncateHoldAuditFiveYearCheck_AndRetiredGucClearIsRejected()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (storeId, liveId, expiredId, boundaryId) = await SeedConstanciasAsync();

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "RetainUntil" < ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date)
            FROM "SubscriptionConstancias" WHERE "Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", expiredId);
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }

        // Future RetainUntil → DELETE blocked.
        await AssertDeleteBlockedAsync(conn, liveId);

        // Boundary: RetainUntil == ART today → blocked (strict <).
        await using (var cmd = new NpgsqlCommand(
            """
            UPDATE "SubscriptionConstancias"
               SET "RetainUntil" = ((now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date)
             WHERE "Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", boundaryId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
        await AssertDeleteBlockedAsync(conn, boundaryId);

        await using (var cmd = new NpgsqlCommand("""TRUNCATE "SubscriptionConstancias";""", conn))
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("TRUNCATE", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        await AssertFiveYearCheckAsync(conn, liveId);

        // Set hold (owner) audits with non-null Reason/Actor.
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""", conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT "Reason", "Actor" FROM "SubscriptionConstanciaRetentionEvents"
            WHERE "ConstanciaId" = @id AND "Action" = 'SetHold';
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.False(r.IsDBNull(0));
            Assert.False(r.IsDBNull(1));
        }

        // Regression probe (Reviewer L-5): retired GUC is NOT a live release mechanism — clear must
        // still fail (same-txn ClearHold audit required). Dedicated app-role coverage:
        // AppRole_QaLegalHoldGucBypass_IsRejected_NoClearHoldEvent.
        await using (var cmd = new NpgsqlCommand(
            """
            SET LOCAL app.constancia_allow_legal_hold_release = '1';
            UPDATE "SubscriptionConstancias" SET "LegalHold" = FALSE WHERE "Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("ClearHold", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        var actor = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        await using (var cmd = new NpgsqlCommand(
            """SELECT public.subscription_constancia_release_legal_hold(@id, 'Litigation', @actor);""", conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            cmd.Parameters.AddWithValue("actor", actor);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FILTER (WHERE "Action" = 'SetHold'),
                   COUNT(*) FILTER (WHERE "Action" = 'ClearHold' AND "Reason" = 'Litigation' AND "Actor" = @actor)
            FROM "SubscriptionConstanciaRetentionEvents"
            WHERE "ConstanciaId" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            cmd.Parameters.AddWithValue("actor", actor);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(1L, r.GetInt64(0));
            Assert.Equal(1L, r.GetInt64(1));
        }

        await using (var cmd = new NpgsqlCommand(
            """DELETE FROM "SubscriptionConstancias" WHERE "Id" = @id;""", conn))
        {
            cmd.Parameters.AddWithValue("id", expiredId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        _ = storeId;
    }

    [Fact]
    public async Task AppRole_SetHoldAndExtend_WritesAudit_AndGucClearFails()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (_, liveId, _, _) = await SeedConstanciasAsync();
        await EnsureAppLoginAsync();

        await using var app = await OpenAsAppLoginAsync();

        // M5: SetHold as app succeeds and writes audit via DEFINER trigger.
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""", app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM "SubscriptionConstanciaRetentionEvents"
            WHERE "ConstanciaId" = @id AND "Action" = 'SetHold' AND "Reason" IS NOT NULL AND "Actor" IS NOT NULL;
            """,
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // Extend RetainUntil as app.
        await using (var cmd = new NpgsqlCommand(
            """
            UPDATE "SubscriptionConstancias"
               SET "RetainUntil" = "RetainUntil" + 10
             WHERE "Id" = @id;
            """,
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM "SubscriptionConstanciaRetentionEvents"
            WHERE "ConstanciaId" = @id AND "Action" = 'ExtendRetainUntil';
            """,
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // M3 / QA High (legalhold-guc-bypass.txt): app SET LOCAL GUC + direct clear must fail;
        // hold stays true and no ClearHold audit row is written.
        await using (var cmd = new NpgsqlCommand(
            """
            SET LOCAL app.constancia_allow_legal_hold_release = '1';
            UPDATE "SubscriptionConstancias" SET "LegalHold" = FALSE WHERE "Id" = @id;
            """,
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("ClearHold", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("app.constancia_allow_legal_hold_release", ex.MessageText, StringComparison.Ordinal);
        }

        await using (var cmd = new NpgsqlCommand(
            """SELECT "LegalHold" FROM "SubscriptionConstancias" WHERE "Id" = @id;""",
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM "SubscriptionConstanciaRetentionEvents"
            WHERE "ConstanciaId" = @id AND "Action" = 'ClearHold';
            """,
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "SubscriptionConstanciaRetentionEvents" (
                "Id", "ConstanciaId", "StoreId", "Action", "Reason", "Actor",
                "PrevRetainUntil", "NewRetainUntil", "At")
            SELECT gen_random_uuid(), c."Id", c."StoreId", 'ClearHold', 'Litigation',
                   'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'::uuid, NULL, NULL, clock_timestamp()
            FROM "SubscriptionConstancias" c WHERE c."Id" = @id;
            """,
            app))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        // H7: frozen columns denied.
        foreach (var col in new[]
                 {
                     "StoreId", "TramiteId", "Kind", "ContentBody", "DecidedAt", "EffectiveAt", "TemplateKey", "CreatedAt"
                 })
        {
            await using var cmd = new NpgsqlCommand(
                $"""SELECT has_column_privilege(current_user, 'public."SubscriptionConstancias"', '{col}', 'UPDATE');""",
                app);
            Assert.False(await cmd.ExecuteScalarAsync() is true);
        }
    }

    /// <summary>
    /// Regression for QA #1181 r2 High / evidence/legalhold-guc-bypass.txt (Architect M3):
    /// <c>arggon_app</c> SET LOCAL GUC + UPDATE LegalHold=FALSE must raise; no ClearHold event.
    /// </summary>
    [Fact]
    public async Task AppRole_QaLegalHoldGucBypass_IsRejected_NoClearHoldEvent()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (_, liveId, _, _) = await SeedConstanciasAsync();
        await EnsureAppLoginAsync();

        // Owner sets the hold so the row is held before the app probe.
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await using var set = new NpgsqlCommand(
                """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""",
                owner);
            set.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await set.ExecuteNonQueryAsync());
        }

        await using var app = await OpenAsAppLoginAsync();
        await using (var tx = await app.BeginTransactionAsync())
        {
            // Exact QA probe shape: SET LOCAL GUC then direct clear as arggon_app login.
            await using (var guc = new NpgsqlCommand(
                """SET LOCAL app.constancia_allow_legal_hold_release = '1';""",
                app))
            {
                guc.Transaction = (NpgsqlTransaction)tx;
                await guc.ExecuteNonQueryAsync();
            }

            await using (var clear = new NpgsqlCommand(
                """UPDATE "SubscriptionConstancias" SET "LegalHold" = FALSE WHERE "Id" = @id;""",
                app))
            {
                clear.Transaction = (NpgsqlTransaction)tx;
                clear.Parameters.AddWithValue("id", liveId);
                var ex = await Assert.ThrowsAsync<PostgresException>(async () => await clear.ExecuteNonQueryAsync());
                Assert.Contains("ClearHold", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            }

            await tx.RollbackAsync();
        }

        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await using (var cmd = new NpgsqlCommand(
                """SELECT "LegalHold" FROM "SubscriptionConstancias" WHERE "Id" = @id;""",
                owner))
            {
                cmd.Parameters.AddWithValue("id", liveId);
                Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
            }

            await using (var cmd = new NpgsqlCommand(
                """
                SELECT COUNT(*) FROM "SubscriptionConstanciaRetentionEvents"
                WHERE "ConstanciaId" = @id AND "Action" = 'ClearHold';
                """,
                owner))
            {
                cmd.Parameters.AddWithValue("id", liveId);
                Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
            }
        }
    }

    /// <summary>
    /// QA #1181 r3 Medium / Architect H8 / Reviewer L-1: release inside SAVEPOINT must succeed
    /// because CreatedXactId stores the top-level xid (xmin would be the subxact xid).
    /// </summary>
    [Fact]
    public async Task ReleaseLegalHold_InsideSavepoint_Succeeds()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (_, liveId, _, _) = await SeedConstanciasAsync();
        var actor = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        await using (var hold = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""",
            conn, (NpgsqlTransaction)tx))
        {
            hold.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await hold.ExecuteNonQueryAsync());
        }

        await using (var sp = new NpgsqlCommand("SAVEPOINT release_sp;", conn, (NpgsqlTransaction)tx))
            await sp.ExecuteNonQueryAsync();

        await using (var rel = new NpgsqlCommand(
            """SELECT public.subscription_constancia_release_legal_hold(@id, 'Litigation', @actor);""",
            conn, (NpgsqlTransaction)tx))
        {
            rel.Parameters.AddWithValue("id", liveId);
            rel.Parameters.AddWithValue("actor", actor);
            await rel.ExecuteNonQueryAsync();
        }

        await using (var chk = new NpgsqlCommand(
            """SELECT "LegalHold" FROM "SubscriptionConstancias" WHERE "Id" = @id;""",
            conn, (NpgsqlTransaction)tx))
        {
            chk.Parameters.AddWithValue("id", liveId);
            Assert.False((bool)(await chk.ExecuteScalarAsync())!);
        }

        await tx.CommitAsync();
    }

    /// <summary>
    /// Same CreatedXactId fix: plpgsql EXCEPTION subtransaction must not break ClearHold matching.
    /// </summary>
    [Fact]
    public async Task ReleaseLegalHold_InsidePlpgsqlExceptionBlock_Succeeds()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (_, liveId, _, _) = await SeedConstanciasAsync();
        var actor = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var hold = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""",
            conn))
        {
            hold.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await hold.ExecuteNonQueryAsync());
        }

        // Guids interpolated into dollar-quoted DO (DO cannot take bind params).
        await using (var cmd = new NpgsqlCommand(
            $"""
            DO $do$
            BEGIN
                BEGIN
                    PERFORM public.subscription_constancia_release_legal_hold(
                        '{liveId:D}'::uuid, 'RegulatoryRequest', '{actor:D}'::uuid);
                EXCEPTION
                    WHEN others THEN
                        RAISE EXCEPTION 'release inside EXCEPTION block failed: %', SQLERRM;
                END;
            END
            $do$;
            """,
            conn))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var chk = new NpgsqlCommand(
            """SELECT "LegalHold" FROM "SubscriptionConstancias" WHERE "Id" = @id;""",
            conn))
        {
            chk.Parameters.AddWithValue("id", liveId);
            Assert.False((bool)(await chk.ExecuteScalarAsync())!);
        }
    }

    /// <summary>
    /// EF BeginTransaction + SaveChanges (nested savepoints) + DEFINER release in the same txn.
    /// </summary>
    [Fact]
    public async Task ReleaseLegalHold_InsideEfTransaction_WithSaveChanges_Succeeds()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (_, liveId, _, _) = await SeedConstanciasAsync();
        var actor = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        await using var ctx = _fixture.CreateContext();
        await using var tx = await ctx.Database.BeginTransactionAsync();

        await ctx.Database.ExecuteSqlRawAsync(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = {0};""",
            liveId);
        // Touch the row through EF so SaveChanges runs inside the ambient transaction (savepoints).
        var row = await ctx.SubscriptionConstancias.SingleAsync(c => c.Id == liveId);
        Assert.True(row.LegalHold);
        row.ExtendRetainUntil(row.RetainUntil.AddDays(1));
        await ctx.SaveChangesAsync();

        await ctx.Database.ExecuteSqlRawAsync(
            """SELECT public.subscription_constancia_release_legal_hold({0}, 'ContadorHold', {1});""",
            liveId,
            actor);

        await ctx.Entry(row).ReloadAsync();
        Assert.False(row.LegalHold);
        await ctx.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Security P3: a ClearHold event committed in an earlier transaction must not satisfy the
    /// freeze guard in a later transaction — app direct clear is rejected.
    /// </summary>
    [Fact]
    public async Task AppRole_StaleCommittedClearHold_CannotClearInLaterTransaction()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();
        var (_, liveId, _, _) = await SeedConstanciasAsync();
        var actor = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        await EnsureAppLoginAsync();

        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();

            await using (var hold = new NpgsqlCommand(
                """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""",
                owner))
            {
                hold.Parameters.AddWithValue("id", liveId);
                Assert.Equal(1, await hold.ExecuteNonQueryAsync());
            }

            // Committed ClearHold in txn 1 (via DEFINER release).
            await using (var rel = new NpgsqlCommand(
                """SELECT public.subscription_constancia_release_legal_hold(@id, 'Litigation', @actor);""",
                owner))
            {
                rel.Parameters.AddWithValue("id", liveId);
                rel.Parameters.AddWithValue("actor", actor);
                await rel.ExecuteNonQueryAsync();
            }

            // Re-hold so a later clear attempt is meaningful.
            await using (var rehold = new NpgsqlCommand(
                """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""",
                owner))
            {
                rehold.Parameters.AddWithValue("id", liveId);
                Assert.Equal(1, await rehold.ExecuteNonQueryAsync());
            }

            await using (var cnt = new NpgsqlCommand(
                """
                SELECT COUNT(*) FROM "SubscriptionConstanciaRetentionEvents"
                WHERE "ConstanciaId" = @id AND "Action" = 'ClearHold';
                """,
                owner))
            {
                cnt.Parameters.AddWithValue("id", liveId);
                Assert.Equal(1L, (long)(await cnt.ExecuteScalarAsync())!);
            }
        }

        // New transaction as arggon_app: stale ClearHold must not unlock the freeze guard.
        await using var app = await OpenAsAppLoginAsync();
        await using (var clear = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = FALSE WHERE "Id" = @id;""",
            app))
        {
            clear.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await clear.ExecuteNonQueryAsync());
            Assert.Contains("ClearHold", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT "LegalHold" FROM "SubscriptionConstancias" WHERE "Id" = @id;""",
                owner);
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }
    }

    private static async Task AssertDeleteBlockedAsync(NpgsqlConnection conn, Guid id)
    {
        await using var cmd = new NpgsqlCommand(
            """DELETE FROM "SubscriptionConstancias" WHERE "Id" = @id;""", conn);
        cmd.Parameters.AddWithValue("id", id);
        var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
        Assert.Contains("DELETE blocked", ex.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task AssertFiveYearCheckAsync(NpgsqlConnection conn, Guid liveId)
    {
        var chkCancelId = Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "SubscriptionCancellationRequests" (
                "Id", "StoreId", "StoreSubscriptionId", "Kind", "TramiteId",
                "RequestedByUserId", "RequestedAt", "HandledAt", "HandlingDeadlineAt",
                "Note", "MpPreapprovalId")
            SELECT @cid, c."StoreId", c."StoreSubscriptionId", c."Kind", 'TRAMITE-745-CHK',
                   NULL, c."RequestedAt", c."RequestedAt", c."RequestedAt" + INTERVAL '72 hours',
                   NULL, NULL
            FROM "SubscriptionConstancias" c WHERE c."Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("cid", chkCancelId);
            cmd.Parameters.AddWithValue("id", liveId);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "SubscriptionConstancias" (
                "Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId",
                "Kind", "TramiteId", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus",
                "ContentBody", "TemplateKey", "CreatedAt", "DecidedAt", "EffectiveAt",
                "RetainUntil", "LegalHold")
            SELECT
                gen_random_uuid(), c."StoreId", c."StoreSubscriptionId", @cid,
                c."Kind", 'TRAMITE-745-CHK', c."RequestedAt", c."DueByAt", c."Channel", c."DeliveryStatus",
                c."ContentBody", c."TemplateKey", c."CreatedAt", c."DecidedAt", c."EffectiveAt",
                ((c."CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), FALSE
            FROM "SubscriptionConstancias" c WHERE c."Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("cid", chkCancelId);
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("23514", ex.SqlState);
        }
    }

    private async Task<(Guid StoreId, Guid LiveId, Guid ExpiredId, Guid BoundaryId)> SeedConstanciasAsync()
    {
        var now = DateTime.Parse("2026-11-04T15:00:00Z").ToUniversalTime();
        var storeId = Guid.Parse("745b2000-0000-4000-8000-000000000001");

        await using var seed = _fixture.CreateContext();
        seed.Stores.Add(new Store(
            storeId, "Ret745", "Addr", null, null, null, null, null, null, "ret745-1", now));
        await seed.SaveChangesAsync();

        var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
        sub.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
        sub.CancelByBaja(now);
        seed.StoreSubscriptions.Add(sub);
        await seed.SaveChangesAsync();

        var reqLive = SubscriptionCancellationRequest.Create(
            storeId, sub.Id, SubscriptionCancelReasons.Baja, "TRAMITE-745-LIVE", now, null, null, null);
        var reqExp = SubscriptionCancellationRequest.Create(
            storeId, sub.Id, SubscriptionCancelReasons.Baja, "TRAMITE-745-EXP", now, null, null, null);
        var reqBound = SubscriptionCancellationRequest.Create(
            storeId, sub.Id, SubscriptionCancelReasons.Baja, "TRAMITE-745-BND", now, null, null, null);
        seed.SubscriptionCancellationRequests.AddRange(reqLive, reqExp, reqBound);
        await seed.SaveChangesAsync();

        var body = ConstanciaTemplateKeys.EmbedMarker(ConstanciaTemplateKeys.Placeholder) + "\ntramiteId=X";
        var live = SubscriptionConstancia.Create(
            storeId, sub.Id, reqLive.Id, SubscriptionCancelReasons.Baja, reqLive.TramiteId,
            requestedAtUtc: now, contentBody: body, templateKey: ConstanciaTemplateKeys.Placeholder,
            createdAtUtc: now);
        var expired = SubscriptionConstancia.Create(
            storeId, sub.Id, reqExp.Id, SubscriptionCancelReasons.Baja, reqExp.TramiteId,
            requestedAtUtc: now.AddYears(-6), contentBody: body, templateKey: ConstanciaTemplateKeys.Placeholder,
            createdAtUtc: now.AddYears(-6));
        var boundary = SubscriptionConstancia.Create(
            storeId, sub.Id, reqBound.Id, SubscriptionCancelReasons.Baja, reqBound.TramiteId,
            requestedAtUtc: now.AddYears(-6), contentBody: body, templateKey: ConstanciaTemplateKeys.Placeholder,
            createdAtUtc: now.AddYears(-6));
        seed.SubscriptionConstancias.AddRange(live, expired, boundary);
        await seed.SaveChangesAsync();
        return (storeId, live.Id, expired.Id, boundary.Id);
    }

    private async Task EnsurePlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private async Task EnsureAppLoginAsync()
    {
        var login = AppLoginName();
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            $"""
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{login}') THEN
                    CREATE ROLE {login} LOGIN PASSWORD '{AppPassword}' IN ROLE arggon_app;
                END IF;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END
            $$;
            """,
            owner);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAsAppLoginAsync()
    {
        var login = AppLoginName();
        var builder = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            Username = login,
            Password = AppPassword,
            Pooling = false
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private string AppLoginName() =>
        "app_" + _fixture.DatabaseName[..Math.Min(20, _fixture.DatabaseName.Length)];
}
