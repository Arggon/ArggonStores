using System.Text;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using CheckAppRoleCluster = ArggonStores.Tests.Common.IsolatedPostgreSqlCluster<ArggonStores.Tests.Common.CheckAppRoleClusterKey>;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// Strict SECURITY DEFINER EXECUTE rule in <c>scripts/db/check-app-role.sql</c> (#1290, follow-up
/// to #1286; release plan §3 item 7). Only <c>arggon_app</c> and the function owner may EXECUTE a
/// DEFINER in public (superusers aside). Every other role fails, and the message names the
/// function (schema-qualified regprocedure), the role and the path: a direct proacl entry,
/// PUBLIC, an inheriting membership chain, or a SET ROLE membership chain.
/// <c>-v app_member_execute=&lt;role&gt;</c> accepts only that role's DIRECT inheriting membership
/// in <c>arggon_app</c> (Security's narrowed switch); nested chains and other members still fail.
/// Runs in the isolated check-app-role cluster (no arggon_app members left by other classes) and
/// in the same non-parallel collection as <see cref="CheckAppRoleAdminMembershipTests"/>.
/// </summary>
[Collection(nameof(CheckAppRoleAdminMembershipTests))]
public class CheckAppRoleDefinerExecuteTests : IClassFixture<IsolatedPostgreSqlClusterLease<CheckAppRoleClusterKey>>
{
    private const string Ci = "-c \"SELECT set_config('arggon.check_ci', '1', false)\"";
    private const string Fn = "public.purge_state_transition(uuid, text, text, text, uuid)";
    private const string FnText = "public.purge_state_transition(uuid,text,text,text,uuid)";
    private const string Rule = "(only arggon_app and the owner may EXECUTE)";
    private static readonly SemaphoreSlim DbGate = new(1, 1);
    private static string? _db;

    private static string Named(string role) => $"-v app_member_execute={role}";

    [Fact]
    public async Task CleanSetup_Passes()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, "");
        Assert.True(exit == 0, output);
        Assert.Contains("app role check passed", output);
        Assert.DoesNotContain("is executable by", output);
        Assert.DoesNotContain("strict DEFINER EXECUTE:", output);
    }

    [Fact]
    public async Task NamedRole_PrintsNotice_EvenWhenNothingMatches()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, Named("dex_nobody"));
        Assert.True(exit == 0, output);
        Assert.Contains("strict DEFINER EXECUTE: -v app_member_execute=dex_nobody is not a direct inheriting member of arggon_app; nothing accepted", output);
    }

    [Fact]
    public async Task DirectGrant_ToAnotherLogin_FailsWithDirectPath()
    {
        var db = await DatabaseAsync();
        var x = NewRole("dir");
        await WithRolesAsync(db, [x], [], $"GRANT EXECUTE ON FUNCTION {Fn} TO {x};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via direct proacl entry {Rule}", output);
        });
    }

    [Fact]
    public async Task DirectGrant_ToHyphenatedLogin_IsQuoted()
    {
        var db = await DatabaseAsync();
        var x = $"dex-h-{Guid.NewGuid():N}"[..20];
        await WithRolesAsync(db, [x], [], $"GRANT EXECUTE ON FUNCTION {Fn} TO {Q(x)};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {Q(x)};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {Q(x)} via direct proacl entry", output);
        });
    }

    [Fact]
    public async Task LoginMemberOfArggonApp_FailsWithArggonAppChain_AndPassesOnlyWhenNamed()
    {
        var db = await DatabaseAsync();
        var x = NewRole("app");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x};", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via SET ROLE membership {x} -> arggon_app (arggon_app can EXECUTE) | membership {x} -> arggon_app (proacl entry for arggon_app) {Rule}", output);

            var (namedExit, named) = await RunCheckAsync(db, Named(x));
            Assert.True(namedExit == 0, named);
            Assert.DoesNotContain($"is executable by {x}", named);
            Assert.Contains($"strict DEFINER EXECUTE: accepted app member {x} (direct inheriting membership in arggon_app only", named);
        });
    }

    [Fact]
    public async Task DifferentDirectMemberOfArggonApp_Fails_WhileTheNamedOnePasses()
    {
        var db = await DatabaseAsync();
        var x = NewRole("api");
        var y = NewRole("oth");
        await WithRolesAsync(db, [x, y], [], $"GRANT arggon_app TO {x}; GRANT arggon_app TO {y};", $"REVOKE arggon_app FROM {x}; REVOKE arggon_app FROM {y};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Named(x));
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {y} via SET ROLE membership {y} -> arggon_app (arggon_app can EXECUTE) | membership {y} -> arggon_app (proacl entry for arggon_app) {Rule}", output);
            Assert.DoesNotContain($"is executable by {x}", output);
        });
    }

    [Fact]
    public async Task NamedMember_WithoutInherit_ButWithSet_Fails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("nis");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x} WITH INHERIT FALSE, SET TRUE;", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Named(x));
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {x} via SET ROLE membership {x} -> arggon_app (arggon_app can EXECUTE) {Rule}", output);
            Assert.Contains("is not a direct inheriting member of arggon_app; nothing accepted", output);
        });
    }

    [Fact]
    public async Task MemberOfArggonApp_WithoutInheritOrSet_IsNotFlagged()
    {
        var db = await DatabaseAsync();
        var x = NewRole("noi");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x} WITH INHERIT FALSE, SET FALSE;", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 0, output);
            Assert.DoesNotContain($"is executable by {x}", output);
        });
    }

    [Fact]
    public async Task SetOnlyMembership_IntoArggonApp_Fails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("sap");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x} WITH INHERIT FALSE, SET TRUE;", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via SET ROLE membership {x} -> arggon_app (arggon_app can EXECUTE) {Rule}", output);
        });
    }

    [Fact]
    public async Task SetOnlyMembership_IntoOwner_Fails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("sow");
        var o = NewRole("o");
        await WithRolesAsync(db, [x], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {x} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "");
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via SET ROLE membership {x} -> {o} (function owner) {Rule}", output);
            });
    }

    [Fact]
    public async Task SetOnlyMembership_IntoDirectGrantee_Fails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("sdg");
        var g = NewRole("g");
        await WithRolesAsync(db, [x], [g],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {g}; GRANT {g} TO {x} WITH INHERIT FALSE, SET TRUE;",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {g};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "");
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {x} via SET ROLE membership {x} -> {g} ({g} can EXECUTE) {Rule}", output);
                Assert.Contains($"is executable by {g} via direct proacl entry {Rule}", output);
            });
    }

    [Fact]
    public async Task SetOnlyMembership_IntoARoleThatInheritsExecute_Fails()
    {
        // SET ROLE m, where m inherits g's EXECUTE: the SET chain is reported up to m.
        var db = await DatabaseAsync();
        var x = NewRole("sin");
        var m = NewRole("m");
        var g = NewRole("g");
        await WithRolesAsync(db, [x], [m, g],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {g}; GRANT {g} TO {m} WITH INHERIT TRUE, SET FALSE; GRANT {m} TO {x} WITH INHERIT FALSE, SET TRUE;",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {g};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "");
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {x} via SET ROLE membership {x} -> {m} ({m} can EXECUTE) {Rule}", output);
            });
    }

    [Fact]
    public async Task MigratorAdminOnlyMembership_APrime_StillPasses()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], [], $"GRANT arggon_app TO {mig} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE;", $"REVOKE arggon_app FROM {mig} CASCADE;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 0, output);
            Assert.DoesNotContain("is executable by", output);
            Assert.Contains($"the only accepted ADMIN member is the named migrator's admin-only membership ({mig})", output);
        });
    }

    [Fact]
    public async Task LoginMemberOfOwner_FailsWithOwnerChain()
    {
        // CI's owner is the bootstrap superuser; move one helper to a NOLOGIN owner for the test.
        var db = await DatabaseAsync();
        var x = NewRole("own");
        var o = NewRole("o");
        await WithRolesAsync(db, [x], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {x} WITH INHERIT TRUE, SET FALSE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "");
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via membership {x} -> {o} (function owner) {Rule}", output);
                Assert.DoesNotContain($"is executable by {o} ", output);
            });
    }

    [Fact]
    public async Task NestedChain_IsReportedWithEveryHop()
    {
        var db = await DatabaseAsync();
        var x = NewRole("nst");
        var l1 = NewRole("l1");
        var l2 = NewRole("l2");
        await WithRolesAsync(db, [x], [l1, l2],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {l2}; GRANT {l2} TO {l1} WITH SET FALSE; GRANT {l1} TO {x} WITH SET FALSE;",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {l2};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "");
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {x} via membership {x} -> {l1} -> {l2} (proacl entry for {l2}) {Rule}", output);
                Assert.Contains($"is executable by {l1} via membership {l1} -> {l2} (proacl entry for {l2}) {Rule}", output);
                Assert.Contains($"is executable by {l2} via direct proacl entry", output);
            });
    }

    [Fact]
    public async Task NestedChain_ToArggonApp_FailsEvenWhenNamed()
    {
        // e.g. api -> azure_pg_admin -> arggon_app: only the DIRECT edge may be accepted.
        var db = await DatabaseAsync();
        var x = NewRole("nap");
        var mid = NewRole("mid");
        await WithRolesAsync(db, [x], [mid], $"GRANT arggon_app TO {mid} WITH SET FALSE; GRANT {mid} TO {x} WITH SET FALSE;", $"REVOKE arggon_app FROM {mid};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {x} via membership {x} -> {mid} -> arggon_app (proacl entry for arggon_app) {Rule}", output);

            var (namedExit, named) = await RunCheckAsync(db, Named(x));
            Assert.True(namedExit == 3, named);
            Assert.Contains($"is executable by {x} via membership {x} -> {mid} -> arggon_app (proacl entry for arggon_app) {Rule}", named);
            Assert.Contains($"-v app_member_execute={x} is not a direct inheriting member of arggon_app; nothing accepted", named);
        });
    }

    [Fact]
    public async Task NamedMember_WithASecondPath_StillFails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("two");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x}; GRANT EXECUTE ON FUNCTION {Fn} TO {x};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {x}; REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Named(x));
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {x} via direct proacl entry {Rule}", output);
        });
    }

    [Fact]
    public async Task PublicGrant_FailsWithPublicPath()
    {
        var db = await DatabaseAsync();
        await WithRolesAsync(db, [], [], $"GRANT EXECUTE ON FUNCTION {Fn} TO PUBLIC;", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM PUBLIC;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by PUBLIC via PUBLIC proacl entry {Rule}", output);
        });
    }

    [Fact]
    public async Task DatabaseOwnerEdge_AndBuiltInRole_AreReported()
    {
        // pg_* roles are not excluded, and the implicit datdba -> pg_database_owner edge is followed.
        var db = await DatabaseAsync();
        var dbo = NewRole("dbo");
        await WithRolesAsync(db, [], [dbo],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO pg_database_owner; ALTER DATABASE {db} OWNER TO {dbo};",
            $"ALTER DATABASE {db} OWNER TO postgres; REVOKE EXECUTE ON FUNCTION {Fn} FROM pg_database_owner;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "");
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by pg_database_owner via direct proacl entry {Rule}", output);
                Assert.Contains($"is executable by {dbo} via membership {dbo} -> pg_database_owner (proacl entry for pg_database_owner) {Rule}", output);
            });
    }

    [Fact]
    public async Task Superuser_IsNotFlagged()
    {
        var db = await DatabaseAsync();
        var s = NewRole("su");
        await WithRolesAsync(db, [s], [], $"ALTER ROLE {s} SUPERUSER; GRANT EXECUTE ON FUNCTION {Fn} TO {s};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {s};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 0, output);
            Assert.DoesNotContain(s, output);
        });
    }

    [Fact]
    public async Task HostileSearchPath_AndShadowingCatalogView_DoNotHideAFinding()
    {
        // Reviewer L2/L3: the strict block pins search_path, so a public.pg_roles view that hides
        // the grantee, under search_path = public, pg_catalog, changes nothing.
        var db = await DatabaseAsync();
        var x = NewRole("hsp");
        await WithRolesAsync(db, [x], [],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {x}; CREATE VIEW public.pg_roles AS SELECT * FROM pg_catalog.pg_roles WHERE rolname <> '{x}';",
            $"DROP VIEW public.pg_roles; REVOKE EXECUTE ON FUNCTION {Fn} FROM {x};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, "-c \"SET search_path = public, pg_catalog\"");
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via direct proacl entry {Rule}", output);
            });
    }

    [Fact]
    public async Task NpgsqlCaller_UsesTheGuc()
    {
        var db = await DatabaseAsync();
        var x = NewRole("guc");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x};", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var script = CheckAppRoleAdminMembershipTests.StripPsqlPreamble(await File.ReadAllTextAsync(ScriptPath()));
            await using var conn = await OpenAsync(db);
            await ExecAsync(conn, "SELECT set_config('arggon.check_ci', '1', false);");
            await ExecAsync(conn, "SELECT set_config('arggon.check_app_member_execute', '', false);");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(conn, script));
            Assert.Contains($"is executable by {x} via SET ROLE membership {x} -> arggon_app", ex.MessageText, StringComparison.Ordinal);
            await ExecAsync(conn, $"SELECT set_config('arggon.check_app_member_execute', '{x}', false);");
            await ExecAsync(conn, script);
        });
    }

    private static string NewRole(string prefix) => $"dex_{prefix}_{Guid.NewGuid():N}"[..20];

    private static string Q(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static async Task WithRolesAsync(string db, string[] logins, string[] groups, string setup, string cleanup, Func<Task> body)
    {
        await using var conn = await OpenAsync(db);
        var create = string.Concat(logins.Select(r => $"CREATE ROLE {Q(r)} LOGIN; ")) + string.Concat(groups.Select(r => $"CREATE ROLE {Q(r)} NOLOGIN; "));
        if (create.Length > 0)
        {
            await ExecAsync(conn, create);
        }

        try
        {
            await ExecAsync(conn, setup);
            await body();
        }
        finally
        {
            // Every step runs even if an earlier one throws, so roles never leak into later tests.
            var errors = new List<Exception>();
            foreach (var sql in new[] { cleanup }.Concat(logins.Concat(groups).Select(r => $"DROP OWNED BY {Q(r)}; DROP ROLE IF EXISTS {Q(r)};")))
            {
                try
                {
                    await ExecAsync(conn, sql);
                }
                catch (PostgresException ex)
                {
                    errors.Add(ex);
                }
            }

            if (errors.Count > 0)
            {
                throw new AggregateException("check-app-role test cleanup failed", errors);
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

            var name = $"dexec_{Guid.NewGuid():N}"[..30];
            var options = new DbContextOptionsBuilder<PosDbContext>()
                .UseNpgsql(CheckAppRoleCluster.GetConnectionString(name)).Options;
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
        var container = CheckAppRoleCluster.Container;
        var path = $"/tmp/{Guid.NewGuid():N}-check-app-role.sql";
        await container.CopyAsync(await File.ReadAllBytesAsync(ScriptPath()), path);
        var cmd = $"psql -U postgres -d {db} -X {Ci} {vars} -f {path}";
        var result = await container.ExecAsync(["sh", "-c", cmd]);
        return (result.ExitCode ?? -1, new StringBuilder(result.Stdout).Append(result.Stderr).ToString());
    }

    private static async Task<NpgsqlConnection> OpenAsync(string db)
    {
        var cs = new NpgsqlConnectionStringBuilder(CheckAppRoleCluster.GetConnectionString(db)) { Pooling = false }.ConnectionString;
        var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task ExecAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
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
