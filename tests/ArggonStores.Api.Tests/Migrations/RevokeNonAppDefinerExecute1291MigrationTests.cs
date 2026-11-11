using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #1291 step 1 (<c>20261110140000_RevokeNonAppDefinerExecute1291</c>, parent
/// <c>20261110013000_BackfillLegacyReceiverCuitMissingHooks1259</c>). Reproduces the prod
/// default ACL (migrator → API login: EXECUTE on functions, DML on tables, USAGE/SELECT on
/// sequences) before the helpers exist, so the helpers get a direct API entry as on the clone.
/// Roles are cluster-wide (a member of <c>arggon_app</c> would show up in other classes'
/// checks), so this class runs in its own isolated cluster.
/// </summary>
public sealed class RevokeNonAppDefinerExecute1291MigrationTests
    : IClassFixture<IsolatedPostgreSqlClusterLease<RevokeNonAppDefinerExecute1291MigrationTests>>
{
    private const string AppDbRole = "20261024180000_AddAppDbRole";
    private const string Parent = "20261110013000_BackfillLegacyReceiverCuitMissingHooks1259";
    private const string M57 = "20261110140000_RevokeNonAppDefinerExecute1291";

    private static readonly string[] Helpers =
    [
        "public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)",
        "public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)",
        "public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)",
        "public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)",
        "public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)",
        "public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone)",
        "public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid)",
        "public.purge_state_transition(uuid,text,text,text,uuid)",
        "public.subscription_constancia_release_legal_hold(uuid,text,uuid)",
        "public.subscription_constancia_retention_audit()",
    ];

    private static readonly string HelperArray =
        "ARRAY[" + string.Join(",", Helpers.Select(h => $"'{h}'::regprocedure")) + "]";

    [Fact]
    public async Task Up_RevokesDirectAndPublic_DropsFunctionDefaultAcl_KeepsAppOwnerAndTableSequenceDefaults_DownNoOp_ReUpIdempotent()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var db = "m57_main_" + suffix;
        var api = "api-identity-" + suffix; // hyphen like the Azure login: needs quoting
        var qApi = Quote(api);
        await ExecAsync("postgres", $"CREATE ROLE {qApi} LOGIN;");
        try
        {
            await MigratePlainAsync(db, AppDbRole);
            await ExecAsync(db, $"""
                ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT EXECUTE ON FUNCTIONS TO {qApi};
                ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {qApi};
                ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO {qApi};
                """);
            await MigratePlainAsync(db, Parent);

            Assert.Equal(10L, await DirectEntriesAsync(db, api));
            await ExecAsync(db, $"GRANT EXECUTE ON FUNCTION {Helpers[4]} TO PUBLIC;");
            Assert.True(await ScalarAsync<bool>(db, $"SELECT has_function_privilege('public', '{Helpers[4]}'::regprocedure, 'EXECUTE');"));
            var appBefore = await AppExecutableAsync(db);
            Assert.NotEmpty(appBefore);

            var notices = await MigrateCapturingAsync(db, M57);

            Assert.Equal(0L, await DirectEntriesAsync(db, api));
            Assert.Equal(0L, await ScalarAsync<long>(db,
                $"SELECT count(*) FROM unnest({HelperArray}) f WHERE has_function_privilege({Lit(api)}, f, 'EXECUTE');"));
            Assert.False(await ScalarAsync<bool>(db, $"SELECT has_function_privilege('public', '{Helpers[4]}'::regprocedure, 'EXECUTE');"));
            Assert.Equal(appBefore, await AppExecutableAsync(db));
            Assert.Equal(10L, await ScalarAsync<long>(db,
                $"SELECT count(*) FROM unnest({HelperArray}) f WHERE has_function_privilege(current_user, f, 'EXECUTE');"));

            Assert.Equal(0L, await DefaultAclPrivsAsync(db, api, 'f'));
            Assert.Equal(4L, await DefaultAclPrivsAsync(db, api, 'r'));
            Assert.Equal(2L, await DefaultAclPrivsAsync(db, api, 'S'));

            Assert.Equal(11, notices.Count(n => n.MessageText.StartsWith("#1291 revoked EXECUTE on ", StringComparison.Ordinal)));
            Assert.Single(notices, n => n.MessageText.Contains("from PUBLIC", StringComparison.Ordinal));
            Assert.Single(notices, n => n.MessageText.StartsWith("#1291 removed default EXECUTE on FUNCTIONS (schema public) for " + api, StringComparison.Ordinal));
            Assert.DoesNotContain(notices, n => n.Severity == "WARNING");

            // Later objects: functions get no API entry; tables still get the API's DML (PR-B removes it).
            await ExecAsync(db, $"""
                CREATE FUNCTION public.m57_probe_{suffix}() RETURNS int LANGUAGE sql AS 'SELECT 1';
                CREATE TABLE public.m57_probe_{suffix} (id int);
                """);
            Assert.Equal(0L, await ScalarAsync<long>(db, $"""
                SELECT count(*) FROM pg_proc p, aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) a
                WHERE p.oid = 'public.m57_probe_{suffix}()'::regprocedure AND a.grantee = {Lit(api)}::regrole;
                """));
            Assert.True(await ScalarAsync<bool>(db, $"SELECT has_table_privilege({Lit(api)}, 'public.m57_probe_{suffix}', 'UPDATE');"));

            // Down is a no-op: the revoked state stays.
            await MigratePlainAsync(db, Parent);
            Assert.False(await HistoryHasAsync(db, M57));
            Assert.Equal(0L, await DirectEntriesAsync(db, api));
            Assert.Equal(0L, await DefaultAclPrivsAsync(db, api, 'f'));
            Assert.Equal(4L, await DefaultAclPrivsAsync(db, api, 'r'));

            // Re-applying finds nothing to do.
            var again = await MigrateCapturingAsync(db, M57);
            Assert.True(await HistoryHasAsync(db, M57));
            Assert.DoesNotContain(again, n => n.MessageText.StartsWith("#1291 revoked", StringComparison.Ordinal));
            Assert.Contains(again, n => n.MessageText.Contains("(nothing to revoke)", StringComparison.Ordinal));
            Assert.Contains(again, n => n.MessageText == "#1291: no function default privileges to remove");
        }
        finally
        {
            await DropDatabaseAsync(db);
            await ExecAsync("postgres", $"DROP ROLE IF EXISTS {qApi};");
        }
    }

    [Fact]
    public async Task MembershipOnlyPath_WarnsPerRoleAndFunction_ButDoesNotFail()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var db = "m57_member_" + suffix;
        var member = "m57_member_" + suffix;
        try
        {
            await MigratePlainAsync(db, Parent);
            await ExecAsync("postgres", $"CREATE ROLE {member} LOGIN; GRANT arggon_app TO {member};");
            var expected = await ScalarAsync<long>(db,
                $"SELECT count(*) FROM unnest({HelperArray}) f WHERE has_function_privilege('arggon_app', f, 'EXECUTE');");
            Assert.True(expected > 0);

            var notices = await MigrateCapturingAsync(db, M57);

            Assert.True(await HistoryHasAsync(db, M57));
            var warnings = notices.Where(n => n.Severity == "WARNING"
                && n.MessageText.StartsWith($"#1291: role {member} can still EXECUTE ", StringComparison.Ordinal)).ToList();
            Assert.Equal(expected, warnings.Count);
            Assert.All(warnings, w => Assert.Contains(
                $"path: membership inherit chain {member} -> arggon_app (EXECUTE grantee)", w.MessageText, StringComparison.Ordinal));
            Assert.Contains(notices, n => n.MessageText.StartsWith("#1291: 0 ACL entries revoked; ", StringComparison.Ordinal)
                && n.MessageText.Contains($"{expected} effective-only", StringComparison.Ordinal));
        }
        finally
        {
            await DropDatabaseAsync(db);
            await ExecAsync("postgres", $"DROP ROLE IF EXISTS {member};");
        }
    }

    [Fact]
    public async Task GrantByAnotherGrantor_FailsAndRollsBack()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var db = "m57_foreign_" + suffix;
        var grantor = "m57_grantor_" + suffix;
        var grantee = "m57_grantee_" + suffix;
        await ExecAsync("postgres", $"CREATE ROLE {grantor} NOLOGIN; CREATE ROLE {grantee} NOLOGIN;");
        try
        {
            await MigratePlainAsync(db, Parent);
            await ExecAsync(db, $"""
                GRANT EXECUTE ON FUNCTION {Helpers[4]} TO {grantor} WITH GRANT OPTION;
                SET ROLE {grantor};
                GRANT EXECUTE ON FUNCTION {Helpers[4]} TO {grantee};
                RESET ROLE;
                """);

            await Assert.ThrowsAnyAsync<PostgresException>(() => MigrateCapturingAsync(db, M57));

            Assert.False(await HistoryHasAsync(db, M57));
            Assert.Equal(1L, await ScalarAsync<long>(db, $"""
                SELECT count(*) FROM pg_proc p, aclexplode(p.proacl) a
                WHERE p.oid = '{Helpers[4]}'::regprocedure AND a.grantee = '{grantee}'::regrole
                  AND a.grantor = '{grantor}'::regrole;
                """));
            Assert.True(await ScalarAsync<bool>(db,
                $"SELECT has_function_privilege('{grantor}', '{Helpers[4]}'::regprocedure, 'EXECUTE');"));
        }
        finally
        {
            await DropDatabaseAsync(db);
            await ExecAsync("postgres", $"DROP ROLE IF EXISTS {grantee}; DROP ROLE IF EXISTS {grantor};");
        }
    }

    private static string Cs(string db) =>
        IsolatedPostgreSqlCluster<RevokeNonAppDefinerExecute1291MigrationTests>.GetConnectionString(db);

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static string Lit(string value) => "'" + value.Replace("'", "''") + "'";

    private static async Task MigratePlainAsync(string db, string target)
    {
        await using var context = new PosDbContext(new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(Cs(db)).Options);
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private static async Task<List<PostgresNotice>> MigrateCapturingAsync(string db, string target)
    {
        var notices = new List<PostgresNotice>();
        await using var connection = new NpgsqlConnection(Cs(db));
        connection.Notice += (_, e) =>
        {
            lock (notices)
            {
                notices.Add(e.Notice);
            }
        };
        await using var context = new PosDbContext(new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(connection).Options);
        await context.GetService<IMigrator>().MigrateAsync(target);
        lock (notices)
        {
            return notices.ToList();
        }
    }

    private static async Task DropDatabaseAsync(string db)
    {
        NpgsqlConnection.ClearAllPools();
        await ExecAsync("postgres", $"DROP DATABASE IF EXISTS {db} WITH (FORCE);");
    }

    private static Task<long> DirectEntriesAsync(string db, string role) =>
        ScalarAsync<long>(db, $"""
            SELECT count(*) FROM unnest({HelperArray}) f
            JOIN pg_proc p ON p.oid = f
            CROSS JOIN LATERAL aclexplode(p.proacl) a
            WHERE a.grantee = {Lit(role)}::regrole AND a.privilege_type = 'EXECUTE';
            """);

    private static Task<long> DefaultAclPrivsAsync(string db, string role, char objType) =>
        ScalarAsync<long>(db, $"""
            SELECT count(*) FROM pg_default_acl d CROSS JOIN LATERAL aclexplode(d.defaclacl) a
            WHERE d.defaclrole = (SELECT oid FROM pg_roles WHERE rolname = current_user)
              AND d.defaclnamespace = 'public'::regnamespace AND d.defaclobjtype = '{objType}'
              AND a.grantee = {Lit(role)}::regrole;
            """);

    private static async Task<List<string>> AppExecutableAsync(string db)
    {
        var list = new List<string>();
        await using var connection = new NpgsqlConnection(Cs(db));
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            $"SELECT f::text FROM unnest({HelperArray}) f WHERE has_function_privilege('arggon_app', f, 'EXECUTE') ORDER BY 1;",
            connection);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(reader.GetString(0));
        }

        return list;
    }

    private static Task<bool> HistoryHasAsync(string db, string migrationId) =>
        ScalarAsync<bool>(db, $"SELECT EXISTS (SELECT 1 FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = {Lit(migrationId)});");

    private static async Task ExecAsync(string db, string sql)
    {
        await using var connection = new NpgsqlConnection(Cs(db));
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(string db, string sql)
    {
        await using var connection = new NpgsqlConnection(Cs(db));
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, connection);
        var result = await cmd.ExecuteScalarAsync();
        return (T)result!;
    }
}
