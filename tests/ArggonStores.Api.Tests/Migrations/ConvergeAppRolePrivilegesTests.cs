using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Migrations;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

public sealed class ConvergeAppRolePrivilegesTests
    : IClassFixture<IsolatedPostgreSqlClusterLease<ConvergeAppRolePrivilegesTests>>
{
    private const string AppPassword = "converge-app-test";

    private const string CoarseMatrix = """
        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO arggon_app;
        GRANT ALL ON ALL SEQUENCES IN SCHEMA public TO arggon_app;
        GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO arggon_app;
        GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO PUBLIC;
        DO $$
        DECLARE r record;
        BEGIN
            FOR r IN
                SELECT c.oid AS relid, a.attname
                FROM pg_catalog.pg_attribute a
                JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
                WHERE c.relnamespace = 'public'::regnamespace AND a.attnum > 0 AND NOT a.attisdropped
                  AND a.attacl IS NOT NULL
            LOOP
                EXECUTE pg_catalog.format('REVOKE ALL (%I) ON TABLE %s FROM arggon_app', r.attname, r.relid::regclass);
            END LOOP;
        END
        $$;
        ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO arggon_app;
        ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT ALL ON SEQUENCES TO arggon_app;
        ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT EXECUTE ON FUNCTIONS TO arggon_app;
        ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER GRANT EXECUTE ON FUNCTIONS TO arggon_app;
        """;

    private const string Catalog = """
        SELECT kind || '|' || object || '|' || coalesce(column_name, '') || '|' || g.grantee || '|' || privilege_type
        FROM (
            SELECT 'schema'::text AS kind, n.nspname AS object, NULL::text AS column_name, a.grantee, a.privilege_type
            FROM pg_catalog.pg_namespace n,
                 LATERAL pg_catalog.aclexplode(coalesce(n.nspacl, pg_catalog.acldefault('n', n.nspowner))) a
            WHERE n.nspname = 'public'
            UNION ALL
            SELECT 'relation', c.relname, NULL, a.grantee, a.privilege_type
            FROM pg_catalog.pg_class c,
                 LATERAL pg_catalog.aclexplode(coalesce(c.relacl, pg_catalog.acldefault(c.relkind, c.relowner))) a
            WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm', 'f', 'S')
            UNION ALL
            SELECT 'column', c.relname, att.attname, a.grantee, a.privilege_type
            FROM pg_catalog.pg_attribute att
            JOIN pg_catalog.pg_class c ON c.oid = att.attrelid,
                 LATERAL pg_catalog.aclexplode(att.attacl) a
            WHERE c.relnamespace = 'public'::regnamespace AND att.attnum > 0 AND NOT att.attisdropped
              AND att.attacl IS NOT NULL
            UNION ALL
            SELECT 'function', p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')', NULL,
                   a.grantee, a.privilege_type
            FROM pg_catalog.pg_proc p,
                 LATERAL pg_catalog.aclexplode(coalesce(p.proacl, pg_catalog.acldefault('f', p.proowner))) a
            WHERE p.pronamespace = 'public'::regnamespace
            UNION ALL
            SELECT 'default ' || d.defaclobjtype::text,
                   CASE WHEN d.defaclrole = (SELECT relowner FROM pg_catalog.pg_class
                                             WHERE oid = 'public."__EFMigrationsHistory"'::regclass)
                        THEN 'owner' ELSE d.defaclrole::regrole::text END || '|' || coalesce(n.nspname, ''),
                   NULL, a.grantee, a.privilege_type
            FROM pg_catalog.pg_default_acl d
            LEFT JOIN pg_catalog.pg_namespace n ON n.oid = d.defaclnamespace,
                 LATERAL pg_catalog.aclexplode(d.defaclacl) a
        ) t
        CROSS JOIN LATERAL (
            SELECT CASE WHEN t.grantee = 0 THEN 'PUBLIC' ELSE t.grantee::regrole::text END AS grantee
        ) g
        WHERE g.grantee IN ('arggon_app', 'PUBLIC')
        ORDER BY 1;
        """;

    private const string RawCatalog = """
        SELECT 'nspacl|' || n.oid::regnamespace::text || '|' || coalesce(n.nspacl::text, '<default>')
        FROM pg_catalog.pg_namespace n WHERE n.nspname = 'public'
        UNION ALL
        SELECT 'relacl|' || c.oid::regclass::text || '|' || coalesce(c.relacl::text, '<default>')
        FROM pg_catalog.pg_class c
        WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'S', 'v', 'm')
        UNION ALL
        SELECT 'attacl|' || att.attrelid::regclass::text || '.' || att.attname || '|' || att.attacl::text
        FROM pg_catalog.pg_attribute att
        WHERE att.attrelid IN (SELECT oid FROM pg_catalog.pg_class WHERE relnamespace = 'public'::regnamespace)
          AND att.attnum > 0 AND NOT att.attisdropped AND att.attacl IS NOT NULL
        UNION ALL
        SELECT 'proacl|' || p.oid::regprocedure::text || '|' || coalesce(p.proacl::text, '<default>')
        FROM pg_catalog.pg_proc p WHERE p.pronamespace = 'public'::regnamespace
        UNION ALL
        SELECT 'defacl|' || d.defaclobjtype::text || '|' || coalesce(n.nspname, '<global>') || '|'
               || d.defaclrole::regrole::text || '|' || d.defaclacl::text
        FROM pg_catalog.pg_default_acl d
        LEFT JOIN pg_catalog.pg_namespace n ON n.oid = d.defaclnamespace
        ORDER BY 1;
        """;

    [Fact]
    public async Task Statements_OnTheMatrixOfTheMigrations_ChangeNoCatalogEntryAndEmitNoWarning()
    {
        var db = "c140_fresh_" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            await MigrateAsync(db);
            var catalog = await LinesAsync(db, Catalog);
            var raw = await LinesAsync(db, RawCatalog);

            var notices = await ApplyAsync(db);

            Assert.Equal(raw, await LinesAsync(db, RawCatalog));
            Assert.Equal(catalog, await LinesAsync(db, Catalog));
            Assert.DoesNotContain(notices, n => n.Severity == "WARNING");
        }
        finally
        {
            await DropDatabaseAsync(db);
        }
    }

    [Fact]
    public async Task Statements_OnACoarseMatrix_LeaveTheCatalogOfAFreshInstall()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var fresh = "c140_ref_" + suffix;
        var coarse = "c140_coarse_" + suffix;
        var login = "c140_app_" + suffix;
        try
        {
            await MigrateAsync(fresh);
            await MigrateAsync(coarse);
            await ExecAsync("postgres",
                $"CREATE ROLE \"{login}\" LOGIN PASSWORD '{AppPassword}' IN ROLE arggon_app;");
            var expected = await LinesAsync(fresh, Catalog);
            Assert.Equal(expected, await LinesAsync(coarse, Catalog));

            await ExecAsync(coarse, CoarseMatrix);
            Assert.NotEqual(expected, await LinesAsync(coarse, Catalog));
            await using (var app = await OpenAsAppAsync(coarse, login))
            {
                await ExecAsync(app, "UPDATE \"SubscriptionCharges\" SET \"Status\" = \"Status\" WHERE false;");
                await ExecAsync(app, "DELETE FROM \"SubscriptionPlans\" WHERE false;");
                await ExecAsync(app, "UPDATE \"EmailSendRecords\" SET \"StoreId\" = \"StoreId\" WHERE false;");
                Assert.True(await ScalarAsync<bool>(app,
                    "SELECT has_function_privilege('public', 'public.purge_state_transition(uuid,text,text,text,uuid)'::regprocedure, 'EXECUTE');"));
                Assert.True(await ScalarAsync<bool>(app,
                    "SELECT has_function_privilege(current_user, 'public.platform_subscription_attempt_block_truncate()'::regprocedure, 'EXECUTE');"));
            }

            var notices = await ApplyAsync(coarse);

            Assert.Equal(expected, await LinesAsync(coarse, Catalog));
            Assert.DoesNotContain(notices, n => n.Severity == "WARNING");
            await using (var app = await OpenAsAppAsync(coarse, login))
            {
                await ExecAsync(app, "UPDATE \"SubscriptionCharges\" SET \"UpdatedAt\" = now() WHERE false;");
                await AssertDeniedAsync(app, "UPDATE \"SubscriptionCharges\" SET \"Status\" = \"Status\" WHERE false;");
                await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionCharges\" WHERE false;");
                await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionPlans\" WHERE false;");
                await ExecAsync(app, "UPDATE \"EmailSendRecords\" SET \"Status\" = \"Status\" WHERE false;");
                await AssertDeniedAsync(app, "UPDATE \"EmailSendRecords\" SET \"StoreId\" = \"StoreId\" WHERE false;");
                Assert.True(await ScalarAsync<bool>(app,
                    "SELECT has_function_privilege(current_user, 'public.purge_state_transition(uuid,text,text,text,uuid)'::regprocedure, 'EXECUTE');"));
                Assert.False(await ScalarAsync<bool>(app,
                    "SELECT has_function_privilege('public', 'public.purge_state_transition(uuid,text,text,text,uuid)'::regprocedure, 'EXECUTE');"));
                Assert.False(await ScalarAsync<bool>(app,
                    "SELECT has_function_privilege(current_user, 'public.platform_subscription_attempt_block_truncate()'::regprocedure, 'EXECUTE');"));
            }

            const string laterMigration = "GRANT UPDATE (\"StoreId\") ON TABLE public.\"EmailSendRecords\" TO arggon_app;";
            await ExecAsync(fresh, laterMigration);
            await ExecAsync(coarse, laterMigration);
            expected = await LinesAsync(fresh, Catalog);
            await ExecAsync(coarse, CoarseMatrix);
            await ApplyAsync(coarse);

            Assert.NotEqual(expected, await LinesAsync(coarse, Catalog));
        }
        finally
        {
            await DropDatabaseAsync(coarse);
            await DropDatabaseAsync(fresh);
            await ExecAsync("postgres", $"DROP ROLE IF EXISTS \"{login}\";");
        }
    }

    private static string Cs(string db) =>
        IsolatedPostgreSqlCluster<ConvergeAppRolePrivilegesTests>.GetConnectionString(db);

    private static async Task MigrateAsync(string db)
    {
        await using var context = new PosDbContext(new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(Cs(db)).Options);
        await context.GetService<IMigrator>().MigrateAsync();
    }

    private static async Task<List<PostgresNotice>> ApplyAsync(string db)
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
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var statement in ConvergeAppRolePrivileges.Statements)
        {
            await using var command = new NpgsqlCommand(statement, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        lock (notices)
        {
            return notices.ToList();
        }
    }

    private static async Task<NpgsqlConnection> OpenAsAppAsync(string db, string login)
    {
        var builder = new NpgsqlConnectionStringBuilder(Cs(db))
        {
            Username = login,
            Password = AppPassword,
            Pooling = false
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<List<string>> LinesAsync(string db, string sql)
    {
        var lines = new List<string>();
        await using var connection = new NpgsqlConnection(Cs(db));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            lines.Add(reader.GetString(0));
        }

        return lines;
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task ExecAsync(string db, string sql)
    {
        await using var connection = new NpgsqlConnection(Cs(db));
        await connection.OpenAsync();
        await ExecAsync(connection, sql);
    }

    private static async Task AssertDeniedAsync(NpgsqlConnection connection, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    private static async Task DropDatabaseAsync(string db)
    {
        NpgsqlConnection.ClearAllPools();
        await ExecAsync("postgres", $"DROP DATABASE IF EXISTS {db} WITH (FORCE);");
    }
}
