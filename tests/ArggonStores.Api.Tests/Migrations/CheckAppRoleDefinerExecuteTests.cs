using System.Text;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// Strict SECURITY DEFINER EXECUTE rule in <c>scripts/db/check-app-role.sql</c> (follow-up to
/// #1286; release plan §3 item 7). Only <c>arggon_app</c> and the function owner may EXECUTE a
/// DEFINER in public (superusers aside). Every other role fails, and the message names the
/// function (regprocedure), the role and the path: a direct proacl entry, PUBLIC, or the
/// inheriting membership chain. <c>-v allow_app_member_execute=1</c> accepts only chains that
/// end at <c>arggon_app</c> (the post-PR-B shape the rest of the suite models).
/// Roles are cluster-wide, so these run in the same non-parallel collection as
/// <see cref="CheckAppRoleAdminMembershipTests"/>. Other test classes leave logins that are
/// members of <c>arggon_app</c> in the shared container, so strict-mode assertions name the
/// test's own roles instead of requiring an empty failure list.
/// </summary>
[Collection(nameof(CheckAppRoleAdminMembershipTests))]
public class CheckAppRoleDefinerExecuteTests : IClassFixture<SharedPostgreSqlContainerLease>
{
    private const string Ci = "-c \"SELECT set_config('arggon.check_ci', '1', false)\"";
    private const string Allow = "-v allow_app_member_execute=1";
    private const string Fn = "public.purge_state_transition(uuid, text, text, text, uuid)";
    private const string FnText = "purge_state_transition(uuid,text,text,text,uuid)";
    private const string Rule = "(only arggon_app and the owner may EXECUTE)";
    private static readonly SemaphoreSlim DbGate = new(1, 1);
    private static string? _db;

    [Fact]
    public async Task CleanSetup_Passes()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, Allow);
        Assert.True(exit == 0, output);
        Assert.Contains("app role check passed", output);
        Assert.DoesNotContain("is executable by", output);
    }

    [Fact]
    public async Task CleanSetup_Strict_OnlyFlagsArggonAppMembersLeftByOtherTests()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, "");
        var lines = ExecuteFailures(output);
        Assert.True(exit == 0 || lines.Count > 0, output);
        Assert.All(lines, l => Assert.EndsWith("-> arggon_app (proacl entry for arggon_app) " + Rule, l));
    }

    [Fact]
    public async Task DirectGrant_ToAnotherLogin_FailsWithDirectPath()
    {
        var db = await DatabaseAsync();
        var x = NewRole("dir");
        await WithRolesAsync(db, [x], [], $"GRANT EXECUTE ON FUNCTION {Fn} TO {x};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Allow);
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
            var (exit, output) = await RunCheckAsync(db, Allow);
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {Q(x)} via direct proacl entry", output);
        });
    }

    [Fact]
    public async Task LoginMemberOfArggonApp_Inherit_FailsWithArggonAppChain_UnlessAllowed()
    {
        var db = await DatabaseAsync();
        var x = NewRole("app");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x};", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via membership {x} -> arggon_app (proacl entry for arggon_app) {Rule}", output);

            var (allowedExit, allowed) = await RunCheckAsync(db, Allow);
            Assert.True(allowedExit == 0, allowed);
            Assert.DoesNotContain($"is executable by {x}", allowed);
        });
    }

    [Fact]
    public async Task LoginMemberOfArggonApp_WithoutInherit_IsNotFlagged()
    {
        var db = await DatabaseAsync();
        var x = NewRole("noi");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x} WITH INHERIT FALSE;", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (_, output) = await RunCheckAsync(db, "");
            Assert.DoesNotContain($"is executable by {x}", output);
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
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {x};",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Allow);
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
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {l2}; GRANT {l2} TO {l1}; GRANT {l1} TO {x};",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {l2};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Allow);
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {x} via membership {x} -> {l1} -> {l2} (proacl entry for {l2}) {Rule}", output);
                Assert.Contains($"is executable by {l1} via membership {l1} -> {l2} (proacl entry for {l2})", output);
                Assert.Contains($"is executable by {l2} via direct proacl entry", output);
            });
    }

    [Fact]
    public async Task NestedChain_ToArggonApp_FailsStrict_AndIsAcceptedWhenAllowed()
    {
        // e.g. api -> azure_pg_admin -> arggon_app: the hop names the intermediate role.
        var db = await DatabaseAsync();
        var x = NewRole("nap");
        var mid = NewRole("mid");
        await WithRolesAsync(db, [x], [mid], $"GRANT arggon_app TO {mid}; GRANT {mid} TO {x};", $"REVOKE arggon_app FROM {mid};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {x} via membership {x} -> {mid} -> arggon_app (proacl entry for arggon_app)", output);

            var (_, allowed) = await RunCheckAsync(db, Allow);
            Assert.DoesNotContain($"is executable by {x}", allowed);
        });
    }

    [Fact]
    public async Task ArggonAppMember_WithASecondPath_StillFailsWhenAllowed()
    {
        var db = await DatabaseAsync();
        var x = NewRole("two");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x}; GRANT EXECUTE ON FUNCTION {Fn} TO {x};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {x}; REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Allow);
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
            var (exit, output) = await RunCheckAsync(db, Allow);
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by PUBLIC via PUBLIC proacl entry {Rule}", output);
        });
    }

    [Fact]
    public async Task Superuser_IsNotFlagged()
    {
        var db = await DatabaseAsync();
        var s = NewRole("su");
        await WithRolesAsync(db, [s], [], $"ALTER ROLE {s} SUPERUSER; GRANT EXECUTE ON FUNCTION {Fn} TO {s};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {s};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Allow);
            Assert.True(exit == 0, output);
            Assert.DoesNotContain(s, output);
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
            await ExecAsync(conn, "SELECT set_config('arggon.check_allow_app_member_execute', '', false);");
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecAsync(conn, script));
            Assert.Contains($"is executable by {x} via membership {x} -> arggon_app", ex.MessageText, StringComparison.Ordinal);
            await ExecAsync(conn, "SELECT set_config('arggon.check_allow_app_member_execute', '1', false);");
            await ExecAsync(conn, script);
        });
    }

    private static List<string> ExecuteFailures(string output)
    {
        var marker = "app role check failed: ";
        var i = output.IndexOf(marker, StringComparison.Ordinal);
        if (i < 0)
        {
            return [];
        }

        var end = output.IndexOf('\n', i);
        var msg = end < 0 ? output[(i + marker.Length)..] : output[(i + marker.Length)..end];
        return msg.Split("; ").Where(p => p.Contains(" is executable by ", StringComparison.Ordinal)).ToList();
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
            await ExecAsync(conn, cleanup);
            foreach (var r in logins.Concat(groups))
            {
                await ExecAsync(conn, $"DROP OWNED BY {Q(r)}; DROP ROLE IF EXISTS {Q(r)};");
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
        var cmd = $"psql -U postgres -d {db} -X {Ci} {vars} -f {path}";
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
