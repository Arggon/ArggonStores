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
public class DbCheckScriptsTests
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
