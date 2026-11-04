using System.Text;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// The read-only psql gate scripts in <c>scripts/db/</c> (D1 prechecks, D3 owner checks) run through
/// the real <c>psql</c> inside the shared Testcontainers Postgres. Contract: ALL PASS exits 0, any FAIL
/// raises and psql exits 3. psql is run WITHOUT <c>-v ON_ERROR_STOP=1</c>, so these also prove each
/// script sets <c>ON_ERROR_STOP</c> itself.
/// </summary>
public class DbCheckScriptsTests : IClassFixture<SharedPostgreSqlContainerLease>
{
    private const string LastBeforeD1 = "20261016184042_AddSaleCustomer";

    [Fact]
    public async Task D1Prechecks_PreOnPreD1Schema_AllPass()
    {
        var db = await CreateDatabaseAsync("d1pre", LastBeforeD1);
        var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=pre");
        Assert.True(exit == 0, output);
        Assert.Contains("D1 pre checks: ALL PASS", output);
    }

    [Fact]
    public async Task D1Prechecks_C17_IgnoresIdleTxnInOtherDatabase_FailsOnSameDatabase()
    {
        var db = await CreateDatabaseAsync("d1c17", LastBeforeD1);
        var other = await CreateDatabaseAsync("d1c17o", target: null);

        await using (var otherConn = await OpenIdleInTransactionAsync(other))
        {
            var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=pre");
            Assert.True(exit == 0, output);
            Assert.Contains("C17 idle in transaction sessions | PASS | 0", output);
        }

        await using (var sameConn = await OpenIdleInTransactionAsync(db))
        {
            var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=pre");
            Assert.True(exit == 3, output);
            Assert.Contains("C17 idle in transaction sessions | FAIL | 1", output);
        }
    }

    /// <summary>
    /// C14 must scope advisory lock 7590001 to <c>current_database()</c>. pg_locks is cluster-wide,
    /// so a parallel migrator holding the key in another Testcontainers database used to flake this
    /// gate (and the C17 cross-DB test that expects ALL PASS). A same-DB holder must still FAIL.
    /// </summary>
    [Fact]
    public async Task D1Prechecks_C14_IgnoresAdvisoryLockInOtherDatabase_FailsOnSameDatabase()
    {
        var db = await CreateDatabaseAsync("d1c14", LastBeforeD1);
        var other = await CreateDatabaseAsync("d1c14o", target: null);

        await using (var otherConn = await OpenAsync(other))
        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(7590001);", otherConn))
        {
            await lockCmd.ExecuteNonQueryAsync();
            var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=pre");
            Assert.True(exit == 0, output);
            Assert.Contains("C14 advisory lock 7590001 free | PASS | 0", output);
        }

        await using (var sameConn = await OpenAsync(db))
        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(7590001);", sameConn))
        {
            await lockCmd.ExecuteNonQueryAsync();
            var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=pre");
            Assert.True(exit == 3, output);
            Assert.Contains("C14 advisory lock 7590001 free | FAIL | 1", output);
        }
    }

    [Fact]
    public async Task D1Prechecks_C17_FailsOnIdleInAbortedTransactionInSameDatabase()
    {
        var db = await CreateDatabaseAsync("d1c17a", LastBeforeD1);

        await using var conn = await OpenIdleInTransactionAsync(db);
        await using (var cmd = new NpgsqlCommand("SELECT 1/0;", conn))
        {
            await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        }

        await using (var check = await OpenAsync(db))
        await using (var cmd = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE state = 'idle in transaction (aborted)' AND datname = current_database();", check))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=pre");
        Assert.True(exit == 3, output);
        Assert.Contains("C17 idle in transaction sessions | FAIL | 1", output);
    }

    private static async Task<NpgsqlConnection> OpenAsync(string db)
    {
        var cs = new NpgsqlConnectionStringBuilder(SharedPostgreSqlContainer.GetConnectionString(db)) { Pooling = false }.ConnectionString;
        var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<NpgsqlConnection> OpenIdleInTransactionAsync(string db)
    {
        var cs = new NpgsqlConnectionStringBuilder(SharedPostgreSqlContainer.GetConnectionString(db)) { Pooling = false }.ConnectionString;
        var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand("BEGIN; SELECT 1;", conn))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        return conn;
    }

    [Fact]
    public async Task D1Prechecks_PostOnPreD1Schema_FailsWithExit3()
    {
        var db = await CreateDatabaseAsync("d1post", LastBeforeD1);
        var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=post");
        Assert.True(exit == 3, output);
        Assert.Contains("C02 last_migration", output);
        Assert.Contains("FAIL", output);
    }

    [Fact]
    public async Task D3OwnerChecks_PassThenFailWhenApiLoginOwnsATable()
    {
        var db = await CreateDatabaseAsync("d3", target: null);
        var api = "d3api_" + Guid.NewGuid().ToString("N")[..8];
        await ExecAsync(db, $"CREATE ROLE {api} LOGIN;");
        try
        {
            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api}");
            Assert.True(exit == 0, output);
            Assert.Contains("D3 owner checks: ALL PASS", output);

            await ExecAsync(db, $"CREATE TABLE planted_d3 (id int); ALTER TABLE planted_d3 OWNER TO {api};");
            (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api}");
            Assert.True(exit == 3, output);
            Assert.Contains("D01 table owners", output);
        }
        finally
        {
            await ExecAsync(db, $"DROP TABLE IF EXISTS planted_d3; DROP OWNED BY {api}; DROP ROLE {api};");
        }
    }

    [Fact]
    public async Task D3OwnerChecks_D11FailsWhenApiLoginIsAMemberOfTheDatabaseOwner()
    {
        var db = await CreateDatabaseAsync("d3dbown", target: null);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var api = "d3api_" + suffix;
        var dbOwner = "d3dbown_" + suffix;
        // NOINHERIT: MEMBER (not USAGE) must still catch it, since the login can SET ROLE.
        await ExecAsync(db, $"CREATE ROLE {dbOwner} NOLOGIN; CREATE ROLE {api} LOGIN NOINHERIT; GRANT {dbOwner} TO {api}; ALTER DATABASE {db} OWNER TO {dbOwner};");
        try
        {
            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api}");
            Assert.True(exit == 3, output);
            Assert.Matches(@"D11b [^|]*\| FAIL \|[^\n]*owns: database=" + dbOwner, output);
        }
        finally
        {
            await ExecAsync(db, $"ALTER DATABASE {db} OWNER TO postgres; DROP ROLE {api}; DROP ROLE {dbOwner};");
        }
    }

    [Fact]
    public async Task D3OwnerChecks_Strict_PassesForALeastPrivilegeApiLogin()
    {
        var db = await CreateDatabaseAsync("d3strict", target: null);
        var api = "d3api_" + Guid.NewGuid().ToString("N")[..8];
        await ExecAsync(db, $"CREATE ROLE {api} LOGIN; {RevokePublicTemp(db)}");
        try
        {
            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api} -v strict=1");
            Assert.True(exit == 0, output);
            Assert.Contains("d3-owner-checks: strict 1", output);
            Assert.Contains("D3 owner checks: ALL PASS (migrator postgres, strict 1)", output);
        }
        finally
        {
            await ExecAsync(db, $"DROP OWNED BY {api}; DROP ROLE {api};");
        }
    }

    /// <summary>
    /// #949: each least-privilege violation of the API login is INFO by default (exit 0, the API is
    /// still an Entra admin before PR-B) and FAIL with <c>-v strict=1</c> (exit 3). {api} and {db}
    /// are replaced with the test role and database.
    /// </summary>
    [Theory]
    [InlineData(EnsureAzurePgAdmin + " GRANT azure_pg_admin TO {api};", "D13", "")]
    [InlineData("GRANT pg_read_all_data TO {api};", "S01", "")]
    [InlineData("CREATE ROLE {api}_l1 NOLOGIN; GRANT pg_read_all_data TO {api}_l1; GRANT {api}_l1 TO {api};", "S01", "DROP ROLE {api}_l1;")]
    [InlineData("ALTER ROLE {api} CREATEDB;", "S02", "")]
    [InlineData("ALTER ROLE {api} CREATEROLE;", "S02", "")]
    [InlineData("ALTER ROLE {api} BYPASSRLS;", "S02", "")]
    [InlineData("ALTER ROLE {api} REPLICATION;", "S02", "")]
    [InlineData("CREATE ROLE {api}_l2 NOLOGIN CREATEDB; CREATE ROLE {api}_l1 NOLOGIN; GRANT {api}_l2 TO {api}_l1; GRANT {api}_l1 TO {api};", "S02", "DROP ROLE {api}_l1; DROP ROLE {api}_l2;")]
    [InlineData("GRANT CREATE ON DATABASE {db} TO {api};", "S03", "")]
    [InlineData("GRANT TEMPORARY ON DATABASE {db} TO {api};", "S03", "")]
    [InlineData("GRANT CREATE ON SCHEMA public TO {api};", "S03", "")]
    [InlineData("CREATE SCHEMA d3_other; GRANT CREATE ON SCHEMA d3_other TO {api};", "S03", "DROP SCHEMA d3_other;")]
    [InlineData("CREATE FUNCTION public.d3_secdef() RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1';", "S04", "DROP FUNCTION public.d3_secdef();")]
    [InlineData("CREATE FUNCTION public.d3_secdef() RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1'; ALTER EXTENSION plpgsql ADD FUNCTION public.d3_secdef();", "S04", "ALTER EXTENSION plpgsql DROP FUNCTION public.d3_secdef(); DROP FUNCTION public.d3_secdef();")]
    [InlineData("CREATE SCHEMA d3_api_owned AUTHORIZATION {api};", "S05", "")]
    [InlineData("ALTER DEFAULT PRIVILEGES FOR ROLE postgres GRANT SELECT ON TABLES TO PUBLIC;", "S06", "ALTER DEFAULT PRIVILEGES FOR ROLE postgres REVOKE SELECT ON TABLES FROM PUBLIC;")]
    public async Task D3OwnerChecks_ApiLoginViolation_InfoByDefault_FailsInStrictMode(string violation, string check, string cleanup)
    {
        var db = await CreateDatabaseAsync("d3viol", target: null);
        var api = "d3api_" + Guid.NewGuid().ToString("N")[..8];
        await ExecAsync(db, $"CREATE ROLE {api} LOGIN; {RevokePublicTemp(db)}");
        try
        {
            await ExecAsync(db, violation.Replace("{api}", api).Replace("{db}", db));
            var vars = $"-v migrator=postgres -v api_login={api}";

            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", vars);
            Assert.True(exit == 0, output);
            Assert.Matches(check + @" [^|]*\| INFO \|", output);

            (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", vars + " -v strict=1");
            Assert.True(exit == 3, output);
            Assert.Matches(check + @" [^|]*\| FAIL \|", output);
        }
        finally
        {
            await ExecAsync(db, cleanup.Replace("{api}", api) + $" DROP OWNED BY {api}; DROP ROLE {api};");
        }
    }

    [Fact]
    public async Task D3OwnerChecks_Strict_SecurityDefinerAllowlistPasses()
    {
        var db = await CreateDatabaseAsync("d3sdallow", target: null);
        var api = "d3api_" + Guid.NewGuid().ToString("N")[..8];
        await ExecAsync(db, $"CREATE ROLE {api} LOGIN; {RevokePublicTemp(db)} CREATE FUNCTION public.d3_secdef(a int, b varchar) RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1';");
        try
        {
            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api} -v strict=1 -v secdef_allow=' public.d3_secdef(integer,  character varying), other_fn(text, int)'");
            Assert.True(exit == 0, output);
            Assert.Contains("S04 ", output);
        }
        finally
        {
            await ExecAsync(db, $"DROP FUNCTION public.d3_secdef(int, varchar); DROP ROLE {api};");
        }
    }

    [Fact]
    public async Task D3OwnerChecks_PublicCreateOnSchemaPublic_FailsInBothModes()
    {
        var db = await CreateDatabaseAsync("d3pubcr", target: null);
        var api = "d3api_" + Guid.NewGuid().ToString("N")[..8];
        await ExecAsync(db, $"CREATE ROLE {api} LOGIN; {RevokePublicTemp(db)} GRANT CREATE ON SCHEMA public TO PUBLIC;");
        try
        {
            var vars = $"-v migrator=postgres -v api_login={api}";
            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", vars);
            Assert.True(exit == 3, output);
            Assert.Matches(@"D07 [^|]*\| FAIL \|", output);

            (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", vars + " -v strict=1");
            Assert.True(exit == 3, output);
            Assert.Matches(@"S03 [^|]*\| FAIL \|[^\n]*CREATE on schema public", output);
        }
        finally
        {
            await ExecAsync(db, $"REVOKE CREATE ON SCHEMA public FROM PUBLIC; DROP ROLE {api};");
        }
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("TRUE", "1")]
    [InlineData("On", "1")]
    [InlineData("0", "0")]
    [InlineData("False", "0")]
    [InlineData("OFF", "0")]
    public async Task D3OwnerChecks_StrictValue_IsParsedAndPrinted(string value, string expected)
    {
        var (exit, output) = await RunPsqlAsync("postgres", "d3-owner-checks.sql", $"-v migrator=postgres -v api_login=postgres -v strict={value}");
        Assert.Contains($"d3-owner-checks: strict {expected}", output);
        Assert.DoesNotContain("invalid -v strict", output);
        Assert.NotEqual(-1, exit);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("tru")]
    [InlineData("2")]
    [InlineData("''")]
    public async Task D3OwnerChecks_InvalidStrictValue_FailsWithExit3(string value)
    {
        var (exit, output) = await RunPsqlAsync("postgres", "d3-owner-checks.sql", $"-v migrator=postgres -v api_login=postgres -v strict={value}");
        Assert.True(exit == 3, output);
        Assert.Contains("invalid -v strict", output);
        Assert.DoesNotContain("d3-owner-checks: strict", output);
    }

    /// <summary>PUBLIC has TEMP on every new database; strict mode requires it revoked (S03).</summary>
    private static string RevokePublicTemp(string db) => $"REVOKE TEMPORARY ON DATABASE {db} FROM PUBLIC;";

    /// <summary>Creates azure_pg_admin (Azure Flexible Server's admin role) once, race-safe across parallel tests.</summary>
    internal const string EnsureAzurePgAdmin =
        "DO $$BEGIN CREATE ROLE azure_pg_admin NOLOGIN; EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL; END$$;";

    [Fact]
    public async Task D3OwnerChecks_SchemaAndDbOwnedByAzurePgAdmin_IsInfoButPublicObjectsStillFail()
    {
        var db = await CreateDatabaseAsync("d3azure", target: null);
        var api = "d3api_" + Guid.NewGuid().ToString("N")[..8];
        await ExecAsync(db, $"{EnsureAzurePgAdmin} CREATE ROLE {api} LOGIN; GRANT azure_pg_admin TO {api}; ALTER DATABASE {db} OWNER TO azure_pg_admin; ALTER SCHEMA public OWNER TO azure_pg_admin;");
        try
        {
            var (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api}");
            Assert.True(exit == 0, output);
            Assert.Matches(@"D11b [^|]*\| INFO \|[^\n]*only via azure_pg_admin", output);
            Assert.Contains("D3 owner checks: ALL PASS", output);

            (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api} -v strict=1");
            Assert.True(exit == 3, output);
            Assert.Matches(@"D11b [^|]*\| FAIL \|[^\n]*only via azure_pg_admin", output);

            await ExecAsync(db, $"CREATE TABLE planted_d3az (id int); ALTER TABLE planted_d3az OWNER TO azure_pg_admin;");
            (exit, output) = await RunPsqlAsync(db, "d3-owner-checks.sql", $"-v migrator=postgres -v api_login={api}");
            Assert.True(exit == 3, output);
            Assert.Matches(@"D11 [^|]*\| FAIL \|[^\n]*azure_pg_admin", output);
        }
        finally
        {
            await ExecAsync(db, $"DROP TABLE IF EXISTS planted_d3az; ALTER SCHEMA public OWNER TO pg_database_owner; ALTER DATABASE {db} OWNER TO postgres; DROP ROLE {api};");
        }
    }

    [Theory]
    [InlineData("d1-prechecks.sql")]
    [InlineData("d3-owner-checks.sql")]
    [InlineData("restore-verify.sql")]
    public async Task Scripts_SetA2sLockTimeout(string script)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(RepoRoot(), "scripts", "db", script));
        Assert.Contains("SET LOCAL lock_timeout = '2s';", text);
    }

    [Fact]
    public async Task D1Prechecks_InvalidPhase_FailsWithExit3()
    {
        var db = await CreateDatabaseAsync("d1bad", LastBeforeD1);
        var (exit, output) = await RunPsqlAsync(db, "d1-prechecks.sql", "-v phase=Post");
        Assert.True(exit == 3, output);
        Assert.Contains("invalid -v phase=Post", output);
    }

    [Theory]
    [InlineData("-v api_login=x", "missing -v migrator")]
    [InlineData("-v migrator=postgres", "missing -v api_login")]
    public async Task D3OwnerChecks_MissingVariable_FailsWithExit3(string vars, string expected)
    {
        var (exit, output) = await RunPsqlAsync("postgres", "d3-owner-checks.sql", vars);
        Assert.True(exit == 3, output);
        Assert.Contains(expected, output);
    }

    [Fact]
    public async Task RestoreVerify_MissingCutoff_FailsWithExit3()
    {
        var (exit, output) = await RunPsqlAsync("postgres", "restore-verify.sql", "");
        Assert.True(exit == 3, output);
        Assert.Contains("missing -v cutoff", output);
    }

    [Fact]
    public async Task RestoreVerify_ChecksumDoesNotDependOnSessionTimeZone()
    {
        var db = await CreateDatabaseAsync("rv", target: null);
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(SharedPostgreSqlContainer.GetConnectionString(db)).Options;
        await using (var context = new PosDbContext(options))
        {
            context.WebhookEvents.Add(new WebhookEvent(Guid.NewGuid(), "mp", "ref-1", "{}", new DateTime(2026, 10, 1, 12, 30, 45, 123, DateTimeKind.Utc)));
            await context.SaveChangesAsync();
        }

        const string vars = "-v cutoff='2026-10-27 10:00:00+00'";
        var (exitUtc, utc) = await RunPsqlAsync(db, "restore-verify.sql", vars, "PGTZ=UTC PGDATESTYLE='SQL, DMY'");
        var (exitBa, ba) = await RunPsqlAsync(db, "restore-verify.sql", vars, "PGTZ=America/Argentina/Buenos_Aires PGDATESTYLE='German'");
        Assert.True(exitUtc == 0, utc);
        Assert.True(exitBa == 0, ba);

        static string Line(string output) => output.Split('\n').Single(l => l.TrimStart().StartsWith("WebhookEvents", StringComparison.Ordinal) && l.Split('|').Length == 3);
        Assert.Contains("| 1 |", Line(utc).Replace("  ", " "));
        Assert.Equal(Line(utc), Line(ba));
        Assert.Contains("UTC", utc);
        Assert.Contains("ISO, YMD", ba);
    }

    private static async Task<string> CreateDatabaseAsync(string suffix, string? target)
    {
        var name = $"dbcheck_{suffix}_{Guid.NewGuid():N}"[..40];
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(SharedPostgreSqlContainer.GetConnectionString(name)).Options;
        await using var context = new PosDbContext(options);
        await context.Database.EnsureDeletedAsync();
        await context.GetService<IMigrator>().MigrateAsync(target);
        return name;
    }

    private static async Task ExecAsync(string db, string sql)
    {
        await using var conn = new NpgsqlConnection(SharedPostgreSqlContainer.GetConnectionString(db));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<(long Exit, string Output)> RunPsqlAsync(string db, string script, string vars, string env = "")
    {
        var container = SharedPostgreSqlContainer.Container;
        var path = $"/tmp/{Guid.NewGuid():N}-{script}";
        var bytes = await File.ReadAllBytesAsync(Path.Combine(RepoRoot(), "scripts", "db", script));
        await container.CopyAsync(bytes, path);
        var cmd = $"{env} psql -U postgres -d {db} -X {vars} -f {path}";
        var result = await container.ExecAsync(["sh", "-c", cmd]);
        return (result.ExitCode ?? -1, new StringBuilder(result.Stdout).Append(result.Stderr).ToString());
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
