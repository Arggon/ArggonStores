using System.Text;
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
/// raises and psql exits 3 (ON_ERROR_STOP).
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

    private static async Task<(long Exit, string Output)> RunPsqlAsync(string db, string script, string vars)
    {
        var container = SharedPostgreSqlContainer.Container;
        var path = $"/tmp/{Guid.NewGuid():N}-{script}";
        var bytes = await File.ReadAllBytesAsync(Path.Combine(RepoRoot(), "scripts", "db", script));
        await container.CopyAsync(bytes, path);
        var cmd = $"psql -U postgres -d {db} -X -v ON_ERROR_STOP=1 {vars} -f {path}";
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
