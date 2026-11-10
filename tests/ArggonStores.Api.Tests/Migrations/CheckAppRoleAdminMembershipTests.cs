using System.Text;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>Roles are cluster-wide: these tests change <c>arggon_app</c>'s memberships, so they run alone.</summary>
[CollectionDefinition(nameof(CheckAppRoleAdminMembershipTests), DisableParallelization = true)]
public class CheckAppRoleAdminMembershipCollection;

/// <summary>
/// Release plan R-D1 / G-1 (Security's narrow rule). On PG16+ a non-superuser migrator that runs
/// AddAppDbRole's <c>CREATE ROLE arggon_app</c> becomes an ADMIN-only member
/// (admin_option=t, inherit_option=f, set_option=f). <c>scripts/db/check-app-role.sql</c> accepts
/// exactly one such member and only when it is the role passed as <c>-v migrator=</c>; every other
/// shape fails (psql exit 3). The membership is reproduced here with
/// <c>GRANT arggon_app TO … WITH ADMIN TRUE, INHERIT FALSE, SET FALSE</c> (same catalog row), and
/// the script runs through the real <c>psql</c> in the shared PG16 container.
/// The script's version gate is <c>server_version_num &gt;= 160000</c> (PG16+), not 15:
/// <c>inherit_option</c> and <c>set_option</c> exist only on PG16+. On PG &lt; 16 the exemption
/// block does not run and every member is walked (fail closed).
/// </summary>
[Collection(nameof(CheckAppRoleAdminMembershipTests))]
public class CheckAppRoleAdminMembershipTests : IClassFixture<SharedPostgreSqlContainerLease>
{
    private const string Ci = "-c \"SELECT set_config('arggon.check_ci', '1', false)\"";
    private static readonly SemaphoreSlim DbGate = new(1, 1);
    private static string? _db;

    [Fact]
    public async Task NoAdminMembers_WithoutMigratorVariable_Passes()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, "");
        Assert.True(exit == 0, output);
        Assert.Contains("app role check passed", output);
        Assert.Contains("no ADMIN membership of arggon_app is present", output);
        Assert.DoesNotContain("not owner/admin members", output);
    }

    [Fact]
    public async Task MigratorAdminOnly_Passes()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 0, output);
            Assert.Contains("app role check passed", output);
            Assert.Contains($"the only accepted ADMIN member is the named migrator's admin-only membership ({PgQuoteIdent(mig)})", output);
            Assert.DoesNotContain("not owner/admin members", output);
            Assert.DoesNotContain(mig + "I)", output);
        });
    }

    [Fact]
    public async Task MigratorAdminOnly_ViaGuc_PassesForNpgsqlCallers()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var script = StripPsqlPreamble(await File.ReadAllTextAsync(ScriptPath()));
            Assert.DoesNotContain("\\if", script, StringComparison.Ordinal);
            await using var conn = await OpenAsync(db);
            await ExecAsync(conn, "SELECT set_config('arggon.check_ci', '1', false);");
            await ExecAsync(conn, "SELECT set_config('arggon.check_allow_app_member_execute', '1', false);");
            await ExecAsync(conn, $"SELECT set_config('arggon.check_migrator', '{mig}', false);");
            await ExecAsync(conn, script);
            await ExecAsync(conn, "SELECT set_config('arggon.check_migrator', '', false);");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(conn, script));
            Assert.Contains($"{mig} is an ADMIN-only member of arggon_app but -v migrator is missing or empty", ex.MessageText, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task NonMigratorAdminOnly_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var other = NewRole("oth");
        await WithRolesAsync(db, [mig, other], $"GRANT arggon_app TO {other} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 3, output);
            Assert.Contains($"{other} is an ADMIN-only member of arggon_app but is not the migrator ({mig})", output);
        });
    }

    [Theory]
    [InlineData("INHERIT TRUE, SET FALSE", "inherit_option=t, set_option=f")]
    [InlineData("INHERIT FALSE, SET TRUE", "inherit_option=f, set_option=t")]
    [InlineData("INHERIT TRUE, SET TRUE", "inherit_option=t, set_option=t")]
    public async Task MigratorAdminWithInheritOrSet_Fails(string options, string expected)
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, {options};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 3, output);
            Assert.Contains($"{mig} is an ADMIN member of arggon_app with {expected} (only admin-only is accepted)", output);
        });
    }

    [Fact]
    public async Task TwoAdminOnlyMembers_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var other = NewRole("oth");
        await WithRolesAsync(db, [mig, other],
            $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; GRANT arggon_app TO {other} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(exit == 3, output);
                Assert.Contains("arggon_app has 2 ADMIN members (exactly one, the migrator, is accepted)", output);
                Assert.Contains($"{other} is an ADMIN-only member of arggon_app but is not the migrator ({mig})", output);
            });
    }

    [Theory]
    [InlineData("")]
    [InlineData("-v migrator=")]
    public async Task AdminOnlyMember_WithoutMigratorVariable_Fails(string vars)
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, vars);
            Assert.True(exit == 3, output);
            Assert.Contains($"{mig} is an ADMIN-only member of arggon_app but -v migrator is missing or empty", output);
        });
    }

    [Fact]
    public async Task ExemptMigrator_IsNotAnAppRole_ButANonAdminMigratorMemberIsStillWalked()
    {
        // The exemption covers only the ADMIN-only row. A migrator that is a plain (inherit) member
        // is an app role and is checked as one (here: CREATEROLE is an elevated attribute).
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], $"ALTER ROLE {mig} CREATEROLE; GRANT arggon_app TO {mig};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 3, output);
            Assert.Contains($"{mig} has an elevated attribute", output);
        });

        var mig2 = NewRole("mig");
        await WithRolesAsync(db, [mig2], $"ALTER ROLE {mig2} CREATEROLE; GRANT arggon_app TO {mig2} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig2}");
            Assert.True(exit == 0, output);
        });
    }

    [Theory]
    [InlineData("INHERIT TRUE, SET FALSE")]
    [InlineData("INHERIT FALSE, SET TRUE")]
    public async Task MigratorAdminOnly_PlusInheritOrSetRowFromAnotherGrantor_VoidsExemption(string options)
    {
        // check-app-role.sql:127 — PG16 allows one membership row per grantor. An extra inherit/set
        // row for the same migrator voids the exemption, so the migrator is walked as an app role.
        // The second grantor is given ADMIN only long enough to make the grant, then reduced to a
        // plain member so the "exactly one ADMIN member" check does not fire first.
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var grantor = NewRole("gr");
        await WithRolesAsync(db, [mig, grantor],
            $"ALTER ROLE {QuoteIdent(mig)} CREATEROLE; " +
            $"GRANT arggon_app TO {QuoteIdent(mig)} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; " +
            $"GRANT arggon_app TO {QuoteIdent(grantor)} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; " +
            $"GRANT arggon_app TO {QuoteIdent(mig)} WITH ADMIN FALSE, {options} GRANTED BY {QuoteIdent(grantor)}; " +
            $"GRANT arggon_app TO {QuoteIdent(grantor)} WITH ADMIN FALSE, INHERIT FALSE, SET FALSE;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(exit == 3, output);
                Assert.Contains($"{mig} has an elevated attribute", output);
                Assert.DoesNotContain("arggon_app has 2 ADMIN members", output);
            });
    }

    [Fact]
    public async Task HyphenatedMigratorName_AdminOnly_Passes()
    {
        // Prod migrator is github-actions-arggonstores. Pin the psql -v path with a hyphenated name.
        var db = await DatabaseAsync();
        var mig = $"car-mig-{Guid.NewGuid():N}"[..20];
        await WithRolesAsync(db, [mig], $"GRANT arggon_app TO {QuoteIdent(mig)} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 0, output);
            Assert.Contains("app role check passed", output);
            Assert.Contains($"the only accepted ADMIN member is the named migrator's admin-only membership ({PgQuoteIdent(mig)})", output);
            Assert.DoesNotContain(mig + "I)", output);
        });
    }

    /// <summary>Same contract as the other psql gates: the script sets ON_ERROR_STOP itself.</summary>
    [Fact]
    public async Task Script_SetsOnErrorStopItself()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", async () =>
        {
            var (exit, _) = await RunCheckAsync(db, "-v migrator=someone_else");
            Assert.Equal(3, exit);
        });
    }

    internal static string StripPsqlPreamble(string script)
    {
        const string begin = "-- psql-preamble:begin";
        const string end = "-- psql-preamble:end";
        var b = script.IndexOf(begin, StringComparison.Ordinal);
        var e = script.IndexOf(end, StringComparison.Ordinal);
        if (b < 0 || e < b)
        {
            throw new InvalidOperationException("check-app-role.sql psql preamble markers not found");
        }

        return script[..b] + script[(e + end.Length)..];
    }

    private static string NewRole(string prefix) => $"car_{prefix}_{Guid.NewGuid():N}"[..20];

    private static string QuoteIdent(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    // Matches Postgres quote_ident for the names these tests create (unquoted if [a-z_][a-z0-9_]*).
    private static string PgQuoteIdent(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-z_][a-z0-9_]*$") ? name : QuoteIdent(name);

    private static async Task WithRolesAsync(string db, string[] roles, string setup, Func<Task> body)
    {
        await using var conn = await OpenAsync(db);
        await ExecAsync(conn, string.Concat(roles.Select(r => $"CREATE ROLE {QuoteIdent(r)} LOGIN; ")));
        try
        {
            await ExecAsync(conn, setup);
            await body();
        }
        finally
        {
            // REVOKE without GRANTED BY only drops the current user's grants. A second grantor
            // (the :127 case) leaves a row that would block DROP ROLE, so revoke every pair first,
            // then drop. Drop must be a second pass: dropping inside the revoke loop makes the
            // next iteration's GRANTED BY <dropped role> fail with 42704 (role does not exist).
            foreach (var member in roles)
            {
                foreach (var grantor in roles)
                {
                    await TryExecAsync(conn, $"REVOKE arggon_app FROM {QuoteIdent(member)} GRANTED BY {QuoteIdent(grantor)};");
                }
            }

            foreach (var member in roles)
            {
                await TryExecAsync(conn, $"REVOKE arggon_app FROM {QuoteIdent(member)} CASCADE;");
                await TryExecAsync(conn, $"DROP ROLE IF EXISTS {QuoteIdent(member)};");
            }
        }
    }

    private static async Task<string> DatabaseAsync()
    {
        await DbGate.WaitAsync();
        try
        {
            if (_db is not null)
            {
                return _db;
            }

            var name = $"carole_{Guid.NewGuid():N}"[..30];
            var options = new DbContextOptionsBuilder<PosDbContext>()
                .UseNpgsql(SharedPostgreSqlContainer.GetConnectionString(name)).Options;
            await using var context = new PosDbContext(options);
            await context.Database.EnsureDeletedAsync();
            await context.GetService<IMigrator>().MigrateAsync();
            _db = name;
            return name;
        }
        finally
        {
            DbGate.Release();
        }
    }

    private static async Task<(long Exit, string Output)> RunCheckAsync(string db, string vars)
    {
        var container = SharedPostgreSqlContainer.Container;
        var path = $"/tmp/{Guid.NewGuid():N}-check-app-role.sql";
        await container.CopyAsync(await File.ReadAllBytesAsync(ScriptPath()), path);
        // No -v ON_ERROR_STOP here: the script must set it itself.
        // -v allow_app_member_execute=1: other test classes leave arggon_app member logins in the shared
        // cluster (post-PR-B shape); the strict EXECUTE rule is covered by CheckAppRoleDefinerExecuteTests.
        var cmd = $"psql -U postgres -d {db} -X {Ci} -v allow_app_member_execute=1 {vars} -f {path}";
        var result = await container.ExecAsync(["sh", "-c", cmd]);
        return (result.ExitCode ?? -1, new StringBuilder(result.Stdout).Append(result.Stderr).ToString());
    }

    private static async Task<NpgsqlConnection> OpenAsync(string db)
    {
        var cs = new NpgsqlConnectionStringBuilder(SharedPostgreSqlContainer.GetConnectionString(db)) { Pooling = false }.ConnectionString;
        var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task ExecAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Cleanup must not throw 42704 (undefined_object / role does not exist) and mask the test result.</summary>
    private static async Task TryExecAsync(NpgsqlConnection conn, string sql)
    {
        try
        {
            await ExecAsync(conn, sql);
        }
        catch (PostgresException ex) when (ex.SqlState == "42704")
        {
        }
    }

    private static string ScriptPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Repository root (ArggonStores.slnx) not found."),
            "scripts", "db", "check-app-role.sql");
    }
}
