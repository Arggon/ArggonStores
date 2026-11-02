using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #853 (#815 T0a, ADR-0008): the API connects as a login that is only a member of the
/// non-owner group role <c>arggon_app</c>; the migrator (here the container superuser) owns
/// the tables. These tests run as that real non-owner login.
/// </summary>
public class AppDbRoleMigrationTests : IClassFixture<PostgreSqlDatabaseFixture<AppDbRoleMigrationTests>>
{
    private readonly PostgreSqlDatabaseFixture<AppDbRoleMigrationTests> _fixture;

    public AppDbRoleMigrationTests(PostgreSqlDatabaseFixture<AppDbRoleMigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AppLogin_HasDml_OnAppTables_ButNoDdlOrTruncate()
    {
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"Stores\";") >= 0);
        await ExecAsync(app, "UPDATE \"Stores\" SET \"Name\" = \"Name\" WHERE false;");
        await ExecAsync(app, "DELETE FROM \"Stores\" WHERE false;");

        await AssertDeniedAsync(app, "CREATE TABLE app_ddl_853 (id int);");
        await AssertDeniedAsync(app, "ALTER TABLE \"Stores\" ADD COLUMN x int;");
        await AssertDeniedAsync(app, "TRUNCATE \"Stores\";");
        await AssertDeniedAsync(app, "INSERT INTO \"__EFMigrationsHistory\" VALUES ('x', 'y');");
    }

    [Fact]
    public async Task AppLogin_CannotUpdateOrDelete_AppendOnlyHistory()
    {
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"OrderAttentionHistory\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"OrderAttentionHistory\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"OrderAttentionHistory\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreSubscriptionEvents\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"StoreSubscriptionEvents\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"StoreSubscriptionEvents\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"MerchantAgreementAcceptances\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"MerchantAgreementAcceptances\" SET \"StoreId\" = \"StoreId\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"MerchantAgreementAcceptances\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"MerchantAgreementDocuments\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"MerchantAgreementDocuments\" SET \"Version\" = \"Version\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"MerchantAgreementDocuments\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"FiscalArchiveBillingCharges\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"FiscalArchiveBillingCharges\" SET \"Currency\" = \"Currency\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"FiscalArchiveBillingCharges\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"FiscalArchiveBillingEvents\" SET \"Reason\" = \"Reason\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"FiscalArchiveBillingEvents\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"FiscalArchiveMpPayments\" SET \"Status\" = \"Status\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"FiscalArchiveMpPayments\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreLegalHoldEvents\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"StoreLegalHoldEvents\" SET \"Actor\" = \"Actor\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"StoreLegalHoldEvents\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreOperationalPurgeStates\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"StoreOperationalPurgeStates\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"OperationalPurgeStepAudits\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"OperationalPurgeStepAudits\" SET \"Step\" = \"Step\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"OperationalPurgeStepAudits\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"OperationalPurgeAuthorizations\";") >= 0);
        // Security P2 (#1087): no minting until 1003b-auth — INSERT revoked; consume uses SELECT + UPDATE(ConsumedAt, RunId).
        await AssertDeniedAsync(app, "INSERT INTO \"OperationalPurgeAuthorizations\" (\"Id\", \"StoreId\", \"ApprovedBy\", \"ApprovedAt\", \"ExpiresAt\", \"Reason\") VALUES ('00000000-0000-0000-0000-000000000001'::uuid, '00000000-0000-0000-0000-000000000002'::uuid, '00000000-0000-0000-0000-000000000003'::uuid, now(), now() + interval '1 hour', 'x');");
        await AssertDeniedAsync(app, "DELETE FROM \"OperationalPurgeAuthorizations\" WHERE false;");

        // #1003b: BEFORE TRUNCATE guards + REVOKE — app role must still be denied.
        await AssertDeniedAsync(app, "TRUNCATE \"FiscalArchiveBillingCharges\";");
        await AssertDeniedAsync(app, "TRUNCATE \"FiscalArchiveBillingEvents\";");
        await AssertDeniedAsync(app, "TRUNCATE \"FiscalArchiveMpPayments\";");
        await AssertDeniedAsync(app, "TRUNCATE \"StoreLegalHoldEvents\";");
        await AssertDeniedAsync(app, "TRUNCATE \"OperationalPurgeStepAudits\";");
        await AssertDeniedAsync(app, "TRUNCATE \"OperationalPurgeAuthorizations\";");

        // #1093 S4 — PlatformAudits insert-only (Data low).
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"PlatformAudits\";") >= 0);
        await AssertDeniedAsync(app, "UPDATE \"PlatformAudits\" SET \"Reason\" = \"Reason\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"PlatformAudits\" WHERE false;");
        await AssertDeniedAsync(app, "TRUNCATE \"PlatformAudits\";");
    }

    [Fact]
    public async Task AppLogin_BillingTables_PlansSelectOnly_AndNoDeleteOnLedger()
    {
        // Data N4 / S1: plans SELECT-only; subscriptions/charges/hooks SIU (no DELETE).
        await using var app = await OpenAsAppLoginAsync();

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"SubscriptionPlans\";") >= 0);
        await AssertDeniedAsync(app, "INSERT INTO \"SubscriptionPlans\" SELECT * FROM \"SubscriptionPlans\" WHERE false;");
        await AssertDeniedAsync(app, "UPDATE \"SubscriptionPlans\" SET \"DisplayName\" = \"DisplayName\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionPlans\" WHERE false;");

        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM \"StoreSubscriptions\";") >= 0);
        await AssertDeniedAsync(app, "DELETE FROM \"StoreSubscriptions\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionCharges\" WHERE false;");
        await AssertDeniedAsync(app, "DELETE FROM \"SubscriptionInvoiceHooks\" WHERE false;");
    }

    [Fact]
    public async Task TableCreatedByLaterMigration_GivesAppSelectInsert_NotUpdateDelete()
    {
        await using (var owner = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await owner.OpenAsync();
            await ExecAsync(owner, "CREATE TABLE IF NOT EXISTS later_table_853 (id int GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, v text);");
        }

        await using var app = await OpenAsAppLoginAsync();
        await ExecAsync(app, "INSERT INTO later_table_853 (v) VALUES ('a');");
        Assert.True(await ScalarAsync<long>(app, "SELECT count(*) FROM later_table_853;") >= 1);
        await AssertDeniedAsync(app, "UPDATE later_table_853 SET v = 'b';");
        await AssertDeniedAsync(app, "DELETE FROM later_table_853;");
    }

    [Fact]
    public async Task OwnershipCheck_Passes_ForNonOwnerLogin_AndFails_WhenLoginIsInOwnerRole()
    {
        var login = await EnsureAppLoginAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql"));

        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecAsync(owner, script);

        var tableOwner = await ScalarAsync<string>(owner, "SELECT pg_get_userbyid(relowner)::text FROM pg_class WHERE relname = 'Stores';");
        var elevated = login + "_owner";
        await ExecAsync(owner, $"DROP ROLE IF EXISTS {elevated}; CREATE ROLE {elevated} LOGIN IN ROLE arggon_app;");
        try
        {
            await ExecAsync(owner, $"GRANT \"{tableOwner}\" TO {elevated};");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains("app role check failed", ex.MessageText);
            Assert.Contains(elevated, ex.MessageText);
        }
        finally
        {
            await ExecAsync(owner, $"DROP OWNED BY {elevated}; DROP ROLE {elevated};");
        }
    }

    [Theory]
    [InlineData("create", "GRANT CREATE ON SCHEMA public TO {0};", "REVOKE CREATE ON SCHEMA public FROM {0};", "has CREATE on schema public")]
    [InlineData("wad", "GRANT pg_write_all_data TO {0};", "", "is a member of pg_write_all_data")]
    [InlineData("rad", "GRANT pg_read_all_data TO {0};", "", "is a member of pg_read_all_data")]
    [InlineData("exe", "CREATE ROLE {0}_mid NOLOGIN IN ROLE pg_execute_server_program; GRANT {0}_mid TO {0};", "DROP ROLE IF EXISTS {0}_mid;", "is a member of pg_execute_server_program")]
    [InlineData("rsf", "GRANT pg_read_server_files TO {0};", "", "is a member of pg_read_server_files")]
    [InlineData("wsf", "GRANT pg_write_server_files TO {0};", "", "is a member of pg_write_server_files")]
    [InlineData("sdf", "CREATE FUNCTION public.secdef_853() RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1';", "DROP FUNCTION IF EXISTS public.secdef_853();", "SECURITY DEFINER function public.secdef_853")]
    [InlineData("trn", "GRANT TRUNCATE ON \"Stores\" TO {0};", "", "has TRUNCATE on Stores")]
    [InlineData("all", "GRANT ALL ON \"Stores\" TO {0};", "", "has TRUNCATE on Stores")]
    [InlineData("oah", "GRANT UPDATE ON \"OrderAttentionHistory\" TO {0};", "", "has UPDATE on append-only OrderAttentionHistory")]
    [InlineData("oad", "GRANT DELETE ON \"OrderAttentionHistory\" TO {0};", "", "has DELETE on append-only OrderAttentionHistory")]
    [InlineData("maa", "GRANT UPDATE ON \"MerchantAgreementAcceptances\" TO {0};", "", "has UPDATE on append-only MerchantAgreementAcceptances")]
    [InlineData("mad", "GRANT DELETE ON \"MerchantAgreementAcceptances\" TO {0};", "", "has DELETE on append-only MerchantAgreementAcceptances")]
    [InlineData("mdu", "GRANT UPDATE ON \"MerchantAgreementDocuments\" TO {0};", "", "has UPDATE on append-only MerchantAgreementDocuments")]
    [InlineData("mdd", "GRANT DELETE ON \"MerchantAgreementDocuments\" TO {0};", "", "has DELETE on append-only MerchantAgreementDocuments")]
    [InlineData("facu", "GRANT UPDATE ON \"FiscalArchiveBillingCharges\" TO {0};", "", "has UPDATE on append-only FiscalArchiveBillingCharges")]
    [InlineData("facd", "GRANT DELETE ON \"FiscalArchiveBillingCharges\" TO {0};", "", "has DELETE on append-only FiscalArchiveBillingCharges")]
    [InlineData("faeu", "GRANT UPDATE ON \"FiscalArchiveBillingEvents\" TO {0};", "", "has UPDATE on append-only FiscalArchiveBillingEvents")]
    [InlineData("faed", "GRANT DELETE ON \"FiscalArchiveBillingEvents\" TO {0};", "", "has DELETE on append-only FiscalArchiveBillingEvents")]
    [InlineData("fampu", "GRANT UPDATE ON \"FiscalArchiveMpPayments\" TO {0};", "", "has UPDATE on append-only FiscalArchiveMpPayments")]
    [InlineData("fampd", "GRANT DELETE ON \"FiscalArchiveMpPayments\" TO {0};", "", "has DELETE on append-only FiscalArchiveMpPayments")]
    [InlineData("lheu", "GRANT UPDATE ON \"StoreLegalHoldEvents\" TO {0};", "", "has UPDATE on append-only StoreLegalHoldEvents")]
    [InlineData("lhed", "GRANT DELETE ON \"StoreLegalHoldEvents\" TO {0};", "", "has DELETE on append-only StoreLegalHoldEvents")]
    [InlineData("purged", "GRANT DELETE ON \"StoreOperationalPurgeStates\" TO {0};", "", "has DELETE on append-only StoreOperationalPurgeStates")]
    [InlineData("opau", "GRANT UPDATE ON \"OperationalPurgeStepAudits\" TO {0};", "", "has UPDATE on append-only OperationalPurgeStepAudits")]
    [InlineData("opad", "GRANT DELETE ON \"OperationalPurgeStepAudits\" TO {0};", "", "has DELETE on append-only OperationalPurgeStepAudits")]
    [InlineData("pau", "GRANT UPDATE ON \"PlatformAudits\" TO {0};", "", "has UPDATE on append-only PlatformAudits")]
    [InlineData("pad", "GRANT DELETE ON \"PlatformAudits\" TO {0};", "", "has DELETE on append-only PlatformAudits")]
    [InlineData("opazd", "GRANT DELETE ON \"OperationalPurgeAuthorizations\" TO {0};", "", "has DELETE on append-only OperationalPurgeAuthorizations")]
    [InlineData("opazi", "GRANT INSERT ON \"OperationalPurgeAuthorizations\" TO {0};", "", "has INSERT on append-only OperationalPurgeAuthorizations")]
    [InlineData("efh", "GRANT INSERT ON \"__EFMigrationsHistory\" TO {0};", "", "has INSERT on append-only __EFMigrationsHistory")]
    [InlineData("dtb", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON TABLES FROM arggon_app;", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT ON TABLES TO arggon_app;", "default privileges for arggon_app on tables in public")]
    [InlineData("dsq", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON SEQUENCES FROM arggon_app;", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO arggon_app;", "default privileges for arggon_app on sequences in public")]
    [InlineData("dup", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT UPDATE ON TABLES TO arggon_app;", "ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE UPDATE ON TABLES FROM arggon_app;", "default privileges give arggon_app UPDATE on new tables")]
    public async Task OwnershipCheck_Fails_OnSecurityP3Violations(string tag, string setup, string cleanup, string expected)
    {
        await EnsureAppLoginAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", "check-app-role.sql"));
        var login = "p3_" + tag + "_853";

        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecAsync(owner, $"DROP ROLE IF EXISTS {login}; CREATE ROLE {login} LOGIN IN ROLE arggon_app;");
        try
        {
            await ExecAsync(owner, script);
            await ExecAsync(owner, string.Format(setup, login));
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(owner, script));
            Assert.Contains(expected, ex.MessageText);
        }
        finally
        {
            if (cleanup.Length > 0)
            {
                await ExecAsync(owner, string.Format(cleanup, login));
            }

            await ExecAsync(owner, $"DROP OWNED BY {login}; DROP ROLE {login};");
            await ExecAsync(owner, $"DROP ROLE IF EXISTS {login}_mid;");
        }
    }

    [Fact]
    public async Task AppLogin_RunsEfQueries()
    {
        await using var app = await OpenAsAppLoginAsync();
        var options = new DbContextOptionsBuilder<ArggonStores.Infrastructure.Data.PosDbContext>()
            .UseNpgsql(app.ConnectionString + ";Password=" + AppPassword)
            .Options;
        await using var context = new ArggonStores.Infrastructure.Data.PosDbContext(options);
        Assert.True(await context.Stores.CountAsync() >= 0);
        Assert.True(await context.WebhookEvents.CountAsync() >= 0);
    }

    private const string AppPassword = "app-853-test";

    /// <summary>A login per test database (roles are cluster-wide), member of arggon_app only.</summary>
    private async Task<string> EnsureAppLoginAsync()
    {
        var login = "app_" + _fixture.DatabaseName[..Math.Min(20, _fixture.DatabaseName.Length)];
        await using var owner = new NpgsqlConnection(_fixture.ConnectionString);
        await owner.OpenAsync();
        await ExecAsync(owner, $"""
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{login}') THEN
                    CREATE ROLE {login} LOGIN PASSWORD '{AppPassword}' IN ROLE arggon_app;
                END IF;
            EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
            END
            $$;
            """);
        return login;
    }

    private async Task<NpgsqlConnection> OpenAsAppLoginAsync()
    {
        var login = await EnsureAppLoginAsync();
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

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertDeniedAsync(NpgsqlConnection connection, string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(connection, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (ArggonStores.slnx) not found.");
    }
}
