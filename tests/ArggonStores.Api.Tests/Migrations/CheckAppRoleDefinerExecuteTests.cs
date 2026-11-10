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
        // Expiry forced NULL ('none', test mode) so the result does not depend on the calendar.
        var (exit, output) = await RunCheckAsync(db, NoExpiry);
        Assert.True(exit == 0, output);
        Assert.Contains("app role check passed", output);
        Assert.DoesNotContain("is executable by", output);
        // The only strict-block NOTICE on a clean setup is the inert option B line (c_dayc_expiry NULL).
        var notices = output.Split('\n').Where(l => l.Contains("strict DEFINER EXECUTE:", StringComparison.Ordinal)).ToList();
        Assert.True(notices.Count == 1, output);
        Assert.Contains("option B exception inert (c_dayc_expiry is NULL)", notices[0]);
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

    // Security CHANGES at d887fc4d: -v admin_set_role=<exact role> accepts ONLY SET ROLE paths that
    // start at that role (clone: rehearsaladmin; prod: the #1291 step 3 ops admin, never the api).
    private static string Admin(string role) => $"-v admin_set_role={role}";

    [Fact]
    public async Task NamedAdmin_SetIntoOwner_Passes()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (strictExit, strict) = await RunCheckAsync(db, "");
                Assert.True(strictExit == 3, strict);
                Assert.Contains($"is executable by {adm} via SET ROLE membership {adm} -> {o} (function owner) {Rule}", strict);

                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 0, output);
                Assert.DoesNotContain("is executable by", output);
                Assert.Contains($"strict DEFINER EXECUTE: admin SET ROLE exception {adm} accepted 1 SET ROLE path(s) (owner-only, SET-only; -v admin_set_role): {FnText} via SET ROLE membership {adm} -> {o} (function owner)", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_PrintsNotice_WhenNothingMatches()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, Admin("dex_nobody"));
        Assert.True(exit == 0, output);
        Assert.Contains("strict DEFINER EXECUTE: -v admin_set_role=dex_nobody matched no owner-only SET ROLE path; nothing accepted", output);
    }

    [Fact]
    public async Task AnotherAdmin_SetOnly_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var other = NewRole("oth");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm, other], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {adm} WITH INHERIT FALSE, SET TRUE; GRANT {o} TO {other} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {other} via SET ROLE membership {other} -> {o} (function owner) {Rule}", output);
                Assert.DoesNotContain($"is executable by {adm} ", output);
                Assert.Contains($"admin SET ROLE exception {adm} accepted 1 SET ROLE path(s)", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_SetChainThroughAnotherRole_StartsAtTheAdmin_AndAnotherStartFails()
    {
        // The exception keys on the START of the SET chain: x -> adm -> o is x's path, not adm's.
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var x = NewRole("x");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm, x], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {adm} WITH INHERIT FALSE, SET TRUE; GRANT {adm} TO {x} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {x} via SET ROLE membership {x} -> {adm} -> {o} (function owner) {Rule}", output);
                Assert.DoesNotContain($"is executable by {adm} ", output);
            });
    }

    // Reviewer MEDIUM at d825113c: the admin exception is owner-only. SET from the named admin into
    // a superuser, arggon_app or a direct grantee fails with the normal message.
    [Fact]
    public async Task NamedAdmin_SetIntoSuperuser_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var su = NewRole("su");
        await WithRolesAsync(db, [adm], [su], $"ALTER ROLE {su} SUPERUSER; GRANT {su} TO {adm} WITH INHERIT FALSE, SET TRUE;", "", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Admin(adm));
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {adm} via SET ROLE membership {adm} -> {su} (superuser) {Rule}", output);
            Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
        });
    }

    [Fact]
    public async Task NamedAdmin_SetIntoArggonApp_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        await WithRolesAsync(db, [adm], [], $"GRANT arggon_app TO {adm} WITH INHERIT FALSE, SET TRUE;", $"REVOKE arggon_app FROM {adm};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Admin(adm));
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {adm} via SET ROLE membership {adm} -> arggon_app (arggon_app can EXECUTE) {Rule}", output);
            Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
        });
    }

    [Fact]
    public async Task NamedAdmin_SetIntoDirectGrantee_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var g = NewRole("g");
        await WithRolesAsync(db, [adm], [g],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {g}; GRANT {g} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {g};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {adm} via SET ROLE membership {adm} -> {g} ({g} can EXECUTE) {Rule}", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_SetIntoOwnerThroughASuperuserHop_Fails()
    {
        // adm -> su -> o: the owner target is not enough when a hop is a superuser.
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var su = NewRole("su");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm], [su, o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; ALTER ROLE {su} SUPERUSER; GRANT {o} TO {su} WITH INHERIT FALSE, SET TRUE; GRANT {su} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"SET ROLE membership {adm} -> {su} -> {o} (function owner)", output);
                Assert.Contains($"SET ROLE membership {adm} -> {su} (superuser)", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_SetIntoRoleThatInheritsExecute_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var m = NewRole("m");
        var g = NewRole("g");
        await WithRolesAsync(db, [adm], [m, g],
            $"GRANT EXECUTE ON FUNCTION {Fn} TO {g}; GRANT {g} TO {m} WITH INHERIT TRUE, SET FALSE; GRANT {m} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {g};",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {adm} via SET ROLE membership {adm} -> {m} ({m} can EXECUTE) {Rule}", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_ChainThroughNonMigratorIntermediate_Fails()
    {
        // adm -> hop -> owner with every edge SET-only, but hop is not the -v migrator.
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var mig = NewRole("mig");
        var hop = NewRole("hop");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm, mig], [hop, o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {hop} WITH INHERIT FALSE, SET TRUE; GRANT {hop} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig} {Admin(adm)}");
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {adm} via SET ROLE membership {adm} -> {hop} -> {o} (function owner) {Rule}", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_SetIntoMigrator_ThenMigratorIntoMintOwner_Passes()
    {
        // #1196 shape: the DEFINER owner is a mint-owner role, the migrator has a SET-only edge into
        // it, and the admin has a SET-only edge into the migrator.
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var mig = NewRole("mig");
        var mo = NewRole("mo");
        await WithRolesAsync(db, [adm, mig], [mo],
            $"ALTER FUNCTION {Fn} OWNER TO {mo}; GRANT {mo} TO {mig} WITH INHERIT FALSE, SET TRUE; GRANT {mig} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (bareExit, bare) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(bareExit == 3, bare);
                Assert.Contains($"is executable by {mig} via SET ROLE membership {mig} -> {mo} (function owner) {Rule}", bare);

                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig} {Admin(adm)}");
                Assert.True(exit == 0, output);
                Assert.DoesNotContain("is executable by", output);
                Assert.Contains($"admin SET ROLE exception {adm} accepted 2 SET ROLE path(s) (owner-only, SET-only; -v admin_set_role): ", output);
                Assert.Contains($"{FnText} via SET ROLE membership {adm} -> {mig} -> {mo} (function owner)", output);
                Assert.Contains($"{FnText} via SET ROLE membership {mig} -> {mo} (function owner) [R-D2 migrator hop of the admin path]", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_MigratorHopWithInherit_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var mig = NewRole("mig");
        var mo = NewRole("mo");
        await WithRolesAsync(db, [adm, mig], [mo],
            $"ALTER FUNCTION {Fn} OWNER TO {mo}; GRANT {mo} TO {mig} WITH INHERIT TRUE, SET TRUE; GRANT {mig} TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig} {Admin(adm)}");
                Assert.True(exit == 3, output);
                Assert.Contains($"SET ROLE membership {adm} -> {mig} -> {mo} (function owner)", output);
                Assert.Contains($"is executable by {mig} via SET ROLE membership {mig} -> {mo} (function owner) | membership {mig} -> {mo} (function owner) {Rule}", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_PathThroughAzurePgAdmin_Fails()
    {
        // azure_pg_admin is never an accepted hop, even when it is named as the migrator.
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm], ["azure_pg_admin", o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO azure_pg_admin WITH INHERIT FALSE, SET TRUE; GRANT azure_pg_admin TO {adm} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator=azure_pg_admin {Admin(adm)}");
                Assert.True(exit == 3, output);
                Assert.Contains($"is executable by {adm} via SET ROLE membership {adm} -> azure_pg_admin -> {o} (function owner) {Rule}", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            });
    }

    // Follow-up to #1290 (b): -v api_login=<role> (GUC arggon.check_api_login). After H1 the api login
    // is also hard-coded (c_optb_api_login); the tests create roles with exactly the hard-coded names.
    private const string ApiName = "api_identity-zte5gyclyjcfe";
    private const string DbsName = "db_scripts_identity-zte5gyclyjcfe";

    private static string Api(string role) => $"-v api_login={role}";

    // How the script prints a role name (quote_ident / %I).
    private static string D(string role) =>
        System.Text.RegularExpressions.Regex.IsMatch(role, "^[a-z_][a-z0-9_]*$") ? role : Q(role);

    private static string MintOwnerSetup(string adm, string mig, string mo) =>
        $"ALTER FUNCTION {Fn} OWNER TO {Q(mo)}; GRANT {Q(mo)} TO {Q(mig)} WITH INHERIT FALSE, SET TRUE; GRANT {Q(mig)} TO {Q(adm)} WITH INHERIT FALSE, SET TRUE;";

    [Fact]
    public async Task AdminSetRole_EqualsApiLogin_Fails()
    {
        // With -v api_login set, and with it unset (the hard-coded name still applies).
        var db = await DatabaseAsync();
        var o = NewRole("o");
        await WithRolesAsync(db, [ApiName], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {Q(ApiName)} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                foreach (var vars in new[] { $"{Admin(ApiName)} {Api(ApiName)}", Admin(ApiName) })
                {
                    var (exit, output) = await RunCheckAsync(db, vars);
                    Assert.True(exit == 3, output);
                    Assert.Contains($"-v admin_set_role={D(ApiName)} equals the api login (-v api_login, else c_optb_api_login): the admin SET ROLE exception must never be the API login", output);
                    Assert.Contains($"SECURITY DEFINER {FnText}: api login {D(ApiName)} (-v api_login, else c_optb_api_login) is on the admin SET ROLE path SET ROLE membership {D(ApiName)} -> {o} (function owner); never accepted", output);
                }
            });
    }

    [Fact]
    public async Task ApiLogin_OnAcceptedPath_Fails()
    {
        // The api login sits in the migrator slot of an otherwise accepted admin -> migrator -> owner path.
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var mo = NewRole("mo");
        await WithRolesAsync(db, [adm, ApiName], [mo], MintOwnerSetup(adm, ApiName, mo), $"ALTER FUNCTION {Fn} OWNER TO postgres;", async () =>
        {
            foreach (var vars in new[] { $"-v migrator={ApiName} {Admin(adm)} {Api(ApiName)}", $"-v migrator={ApiName} {Admin(adm)}" })
            {
                var (exit, output) = await RunCheckAsync(db, vars);
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER {FnText}: api login {D(ApiName)} (-v api_login, else c_optb_api_login) is on the admin SET ROLE path SET ROLE membership {adm} -> {D(ApiName)} -> {mo} (function owner); never accepted", output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
            }
        });
    }

    [Fact]
    public async Task ApiLogin_Unset_NoChange()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var mig = NewRole("mig");
        var mo = NewRole("mo");
        await WithRolesAsync(db, [adm, mig], [mo], MintOwnerSetup(adm, mig, mo), $"ALTER FUNCTION {Fn} OWNER TO postgres;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig} {Admin(adm)}");
            Assert.True(exit == 0, output);
            Assert.DoesNotContain("api_login", output);
            Assert.Contains($"admin SET ROLE exception {adm} accepted 2 SET ROLE path(s)", output);

            // Set to the hard-coded name: same verdict, plus the NOTICE naming it.
            var (setExit, set) = await RunCheckAsync(db, $"-v migrator={mig} {Admin(adm)} {Api(ApiName)}");
            Assert.True(setExit == 0, set);
            Assert.Contains($"admin SET ROLE exception {adm} accepted 2 SET ROLE path(s)", set);
            Assert.Contains($"strict DEFINER EXECUTE: api login {D(ApiName)} (-v api_login): never accepted as or on an admin SET ROLE path", set);
        });
    }

    [Fact]
    public async Task ApiLogin_Or_DbScriptsLogin_Mismatch_Fails()
    {
        var db = await DatabaseAsync();
        var (exit, output) = await RunCheckAsync(db, $"{Api("dex_wrong_api")} -v db_scripts_login=dex_wrong_dbs");
        Assert.True(exit == 3, output);
        Assert.Contains($"-v api_login=dex_wrong_api differs from c_optb_api_login={D(ApiName)} (option B L1 is hard-coded; change both in a Security-gated commit)", output);
        Assert.Contains($"-v db_scripts_login=dex_wrong_dbs differs from c_optb_db_scripts_login={D(DbsName)} (option B L2 is hard-coded; change both in a Security-gated commit)", output);
    }

    [Fact]
    public async Task AppMember_DiffersFromApiLogin_Fails()
    {
        var db = await DatabaseAsync();
        await WithRolesAsync(db, [ApiName], [], $"GRANT arggon_app TO {Q(ApiName)};", $"REVOKE arggon_app FROM {Q(ApiName)};", async () =>
        {
            var (sameExit, same) = await RunCheckAsync(db, $"{Named(ApiName)} {Api(ApiName)}");
            Assert.True(sameExit == 0, same);

            var (exit, output) = await RunCheckAsync(db, $"{Named("dex_other_member")} {Api(ApiName)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"-v app_member_execute=dex_other_member differs from -v api_login={D(ApiName)}: PR-B names the API login as the only accepted app member", output);
        });
    }

    // Follow-up to #1290 (a): PG16 keeps one pg_auth_members row per grantor.
    [Fact]
    public async Task NamedAdmin_MultiGrantorHop_WithAnInheritingRow_Fails_AndAllSetOnly_Passes()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var o = NewRole("o");
        var g1 = NewRole("g1");
        var g2 = NewRole("g2");
        await WithRolesAsync(db, [adm], [o, g1, g2],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {g1} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; GRANT {o} TO {g2} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; "
            + $"GRANT {o} TO {adm} WITH INHERIT FALSE, SET TRUE GRANTED BY {g1}; GRANT {o} TO {adm} WITH INHERIT TRUE, SET FALSE GRANTED BY {g2};",
            $"REVOKE {o} FROM {adm} GRANTED BY {g1} CASCADE; REVOKE {o} FROM {adm} GRANTED BY {g2} CASCADE; ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                await using var conn = await OpenAsync(db);
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
                Assert.Contains($"SET ROLE membership {adm} -> {o} (function owner)", output);

                // Make the second grantor's row SET-only too: now every row on the pair is SET-only.
                await ExecAsync(conn, $"REVOKE {o} FROM {adm} GRANTED BY {g2} CASCADE; GRANT {o} TO {adm} WITH INHERIT FALSE, SET TRUE GRANTED BY {g2};");
                Assert.Equal(2L, (long)(await new NpgsqlCommand(
                    $"SELECT count(*) FROM pg_auth_members WHERE member = '{adm}'::regrole AND roleid = '{o}'::regrole", conn).ExecuteScalarAsync())!);
                var (passExit, pass) = await RunCheckAsync(db, Admin(adm));
                Assert.True(passExit == 0, pass);
                Assert.Contains($"admin SET ROLE exception {adm} accepted 1 SET ROLE path(s) (owner-only, SET-only; -v admin_set_role): {FnText} via SET ROLE membership {adm} -> {o} (function owner)", pass);
            });
    }

    // Reviewer L1 on #1290: the migrator -> owner hop on its own still fails, with an admin named
    // that has no path, and with admin_set_role unset.
    [Fact]
    public async Task MigratorIntoOwnerHop_Alone_Fails_WithNoAdminPath_AndWithAdminUnset()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var mig = NewRole("mig");
        var mo = NewRole("mo");
        await WithRolesAsync(db, [adm, mig], [mo],
            $"ALTER FUNCTION {Fn} OWNER TO {mo}; GRANT {mo} TO {mig} WITH INHERIT FALSE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var hop = $"is executable by {mig} via SET ROLE membership {mig} -> {mo} (function owner) {Rule}";
                var (unsetExit, unset) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(unsetExit == 3, unset);
                Assert.Contains(hop, unset);
                Assert.DoesNotContain("admin SET ROLE exception", unset);

                var (noPathExit, noPath) = await RunCheckAsync(db, $"-v migrator={mig} {Admin(adm)}");
                Assert.True(noPathExit == 3, noPath);
                Assert.Contains(hop, noPath);
                Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", noPath);
            });
    }

    [Fact]
    public async Task NamedAdmin_WithInherit_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        var o = NewRole("o");
        await WithRolesAsync(db, [adm], [o],
            $"ALTER FUNCTION {Fn} OWNER TO {o}; GRANT {o} TO {adm} WITH INHERIT TRUE, SET TRUE;",
            $"ALTER FUNCTION {Fn} OWNER TO postgres;",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, Admin(adm));
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by {adm} via SET ROLE membership {adm} -> {o} (function owner) | membership {adm} -> {o} (function owner) {Rule}", output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by -v admin_set_role={adm} without SET ROLE (non-SET path", output);
            });
    }

    [Fact]
    public async Task NamedAdmin_WithDirectGrant_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        await WithRolesAsync(db, [adm], [], $"GRANT EXECUTE ON FUNCTION {Fn} TO {adm};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {adm};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Admin(adm));
            Assert.True(exit == 3, output);
            Assert.Contains($"is executable by {adm} via direct proacl entry {Rule}", output);
            Assert.Contains($"is executable by -v admin_set_role={adm} without SET ROLE", output);
            Assert.Contains($"-v admin_set_role={adm} matched no owner-only SET ROLE path; nothing accepted", output);
        });
    }

    [Fact]
    public async Task NamedAdmin_OwningADefiner_Fails()
    {
        var db = await DatabaseAsync();
        var adm = NewRole("adm");
        await WithRolesAsync(db, [], [adm], $"ALTER FUNCTION {Fn} OWNER TO {adm};", $"ALTER FUNCTION {Fn} OWNER TO postgres;", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Admin(adm));
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is owned by -v admin_set_role={adm} (only the -v migrator's R-D2 ownership is accepted)", output);
        });
    }

    [Fact]
    public async Task NamedAdmin_EqualToAppMember_Fails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("eq");
        await WithRolesAsync(db, [x], [], $"GRANT arggon_app TO {x};", $"REVOKE arggon_app FROM {x};", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{Named(x)} {Admin(x)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"-v admin_set_role={x} equals -v app_member_execute: the admin SET ROLE exception must never be the app/API login", output);
        });
    }

    [Fact]
    public async Task NamedAdmin_Superuser_Fails()
    {
        var db = await DatabaseAsync();
        var s = NewRole("asu");
        await WithRolesAsync(db, [s], [], $"ALTER ROLE {s} SUPERUSER;", "", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, Admin(s));
            Assert.True(exit == 3, output);
            Assert.Contains($"-v admin_set_role={s} is a superuser (a non-SET path: superusers bypass EXECUTE ACLs)", output);
        });
    }

    [Fact]
    public async Task SetOnlyMembership_IntoSuperuser_Fails()
    {
        var db = await DatabaseAsync();
        var x = NewRole("ssu");
        var su = NewRole("su");
        await WithRolesAsync(db, [x], [su], $"ALTER ROLE {su} SUPERUSER; GRANT {su} TO {x} WITH INHERIT FALSE, SET TRUE;", "", async () =>
        {
            var (exit, output) = await RunCheckAsync(db, "");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via SET ROLE membership {x} -> {su} (superuser) {Rule}", output);
            Assert.DoesNotContain($"is executable by {su} ", output);
        });
    }

    // Option B (#1291; Gonzalo accepted 2026-11-10 09:45 ART): exactly three named, expiring lines on
    // the 10 R-D2 helpers. Vanilla PG cannot grant azure_pg_admin's platform-implicit EXECUTE/USAGE,
    // so these tests switch on the tests-only simulation (arggon.check_test_platform_implicit=on) and
    // inject the expiry and today (arggon.check_test_dayc_expiry / arggon.check_test_today). The script
    // honors all three only in test mode (arggon.check_ci=1 AND a superuser session).
    private const string M57 = "20261110140000_RevokeNonAppDefinerExecute1291";
    private const string Expiry = "2026-11-30";

    private static string OptB(string? expiry = Expiry, string today = "2026-11-20")
    {
        var sets = "set_config('arggon.check_test_platform_implicit', 'on', false), "
            + $"set_config('arggon.check_test_today', '{today}', false)"
            + (expiry is null ? "" : $", set_config('arggon.check_test_dayc_expiry', '{expiry}', false)");
        return $"-c \"SELECT {sets}\"";
    }

    private const string NoExpiry = "-c \"SELECT set_config('arggon.check_test_dayc_expiry', 'none', false)\"";

    private static string DbScripts(string role) => $"-v db_scripts_login={role}";

    private static string Accepted(string line, string role, string fn, string how) =>
        $"strict DEFINER EXECUTE: option B {line} accepted: {D(role)} on {fn} via {how} (expires c_dayc_expiry {Expiry})";

    private const string L3How = "platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app)";

    private static string ViaAz(string role) => $"is executable by {D(role)} via SET ROLE membership {D(role)} -> azure_pg_admin (azure_pg_admin can EXECUTE) {Rule}";

    private const string AzUnresolved = "is executable by azure_pg_admin via an unresolved path " + Rule;

    private static Task WithOptionBAsync(string db, string[] logins, string extraSetup, string extraCleanup, bool m57, Func<Task> body) =>
        WithRolesAsync(db, logins, ["azure_pg_admin"],
            string.Concat(logins.Select(l => $"GRANT azure_pg_admin TO {Q(l)}; "))
            + (m57 ? $"INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('{M57}', '10.0.0'); " : "")
            + extraSetup,
            extraCleanup + (m57 ? $"DELETE FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{M57}';" : ""),
            body);

    [Fact]
    public async Task OptionB_EachOfTheThreeLines_IsAccepted_OnTheHelpers()
    {
        var db = await DatabaseAsync();
        var api = ApiName;
        var dbs = DbsName;
        await WithOptionBAsync(db, [api, dbs], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(api)} {DbScripts(dbs)}");
            Assert.True(exit == 0, output);
            Assert.DoesNotContain("is executable by", output);
            Assert.Contains("strict DEFINER EXECUTE: option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291); expires at step 3 completion or Day C + 14 days, whichever is first (c_dayc_expiry 2026-11-30)", output);
            Assert.Contains(Accepted("L1", api, FnText, $"INHERIT membership {D(api)} -> azure_pg_admin"), output);
            Assert.Contains(Accepted("L2", dbs, FnText, $"INHERIT membership {D(dbs)} -> azure_pg_admin"), output);
            Assert.Contains(Accepted("L3", "azure_pg_admin", FnText, L3How), output);
            Assert.Equal(30, output.Split('\n').Count(l => l.Contains("strict DEFINER EXECUTE: option B L", StringComparison.Ordinal)));
        });
    }

    [Fact]
    public async Task OptionB_SamePath_OnANonHelperFunction_Fails()
    {
        var db = await DatabaseAsync();
        var api = ApiName;
        var dbs = DbsName;
        const string nonHelper = "public.dex_optb_nonhelper()";
        await WithOptionBAsync(db, [api, dbs],
            $"CREATE FUNCTION {nonHelper} RETURNS int LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, public AS 'SELECT 1'; REVOKE EXECUTE ON FUNCTION {nonHelper} FROM PUBLIC;",
            $"DROP FUNCTION IF EXISTS {nonHelper};", m57: true, async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(api)} {DbScripts(dbs)}");
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER {nonHelper} {AzUnresolved}", output);
                Assert.Contains($"SECURITY DEFINER {nonHelper} {ViaAz(api)}", output);
                Assert.Contains($"SECURITY DEFINER {nonHelper} {ViaAz(dbs)}", output);
                Assert.Contains(Accepted("L1", api, FnText, $"INHERIT membership {D(api)} -> azure_pg_admin"), output);
            });
    }

    [Fact]
    public async Task OptionB_Expired_Fails()
    {
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB(today: "2026-12-01")} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains("option B exception EXPIRED: today 2026-12-01 is after c_dayc_expiry 2026-11-30 (Day C + 14 days); a new acceptance from Gonzalo is required", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz(api)}", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {AzUnresolved}", output);
            Assert.DoesNotContain("option B L", output);
        });
    }

    [Fact]
    public async Task OptionB_NullExpiry_IsInert_AndFails()
    {
        // Expiry forced NULL ('none'): the pre-Day-C inert state.
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB(expiry: "none")} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains("strict DEFINER EXECUTE: option B exception inert (c_dayc_expiry is NULL); azure_pg_admin lines FAIL", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz(api)}", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {AzUnresolved}", output);
            Assert.DoesNotContain("option B accepted by Gonzalo", output);
        });
    }

    [Fact]
    public async Task OptionB_HardCodedExpiry_Is20261126_InclusiveInArt()
    {
        // No expiry override: the hard-coded c_dayc_expiry (Day C 2026-11-12 + 14 days) applies.
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB(expiry: null, today: "2026-11-26")} {Api(api)}");
            Assert.Contains("option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291)", output);
            Assert.Contains($"strict DEFINER EXECUTE: option B L1 accepted: {D(api)} on {FnText} via INHERIT membership {D(api)} -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)", output);
            Assert.DoesNotContain("EXPIRED", output);

            (exit, output) = await RunCheckAsync(db, $"{OptB(expiry: null, today: "2026-11-27")} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains("option B exception EXPIRED: today 2026-11-27 is after c_dayc_expiry 2026-11-26 (Day C + 14 days); a new acceptance from Gonzalo is required", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz(api)}", output);
            Assert.DoesNotContain("option B L", output);
        });
    }

    [Theory]
    [InlineData("2026-12-01", true, "option B exception EXPIRED (today 2026-12-01 > c_dayc_expiry 2026-11-30); inert, azure_pg_admin lines FAIL")]
    [InlineData("2026-11-20", false, "option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL")]
    public async Task OptionB_ExpiredOrM57Absent_WithNoAzurePgAdminPath_Passes_WithWarning(string today, bool m57, string warning)
    {
        // Inert, not a FAIL on its own: a database with no azure_pg_admin path (CI, dev) passes.
        var db = await DatabaseAsync();
        // No azure_pg_admin role or member at all; only the M57 history row varies.
        await WithRolesAsync(db, [], [],
            m57 ? $"INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('{M57}', '10.0.0'); " : "SELECT 1;",
            m57 ? $"DELETE FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{M57}';" : "SELECT 1;",
            async () =>
        {
            var (exit, output) = await RunCheckAsync(db,
                $"-c \"SELECT set_config('arggon.check_test_today', '{today}', false), set_config('arggon.check_test_dayc_expiry', '{Expiry}', false)\"");
            Assert.True(exit == 0, output);
            Assert.Contains("app role check passed", output);
            Assert.Contains($"strict DEFINER EXECUTE: {warning}", output);
            Assert.DoesNotContain("option B L", output);
        });
    }

    [Fact]
    public async Task OptionB_RehearsalAdminViaAzurePgAdmin_Fails()
    {
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api, "rehearsaladmin"], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz("rehearsaladmin")}", output);
            Assert.Contains(Accepted("L1", api, FnText, $"INHERIT membership {D(api)} -> azure_pg_admin"), output);
            Assert.Contains(Accepted("L3", "azure_pg_admin", FnText, L3How), output);
            Assert.DoesNotContain("accepted: rehearsaladmin", output);
        });
    }

    [Fact]
    public async Task OptionB_M57Absent_Fails()
    {
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api], "", "", m57: false, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"option B exception requires migration {M57} (M57) in __EFMigrationsHistory; it is absent", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz(api)}", output);
            Assert.DoesNotContain("option B L", output);
        });
    }

    [Fact]
    public async Task OptionB_ApiLoginUnset_TheHardCodedNamesStillApply()
    {
        // H1: an unset -v neither widens nor removes anything; L1/L2 match the constants.
        var db = await DatabaseAsync();
        var api = ApiName;
        var dbs = DbsName;
        await WithOptionBAsync(db, [api, dbs], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, OptB());
            Assert.True(exit == 0, output);
            Assert.Contains(Accepted("L1", api, FnText, $"INHERIT membership {D(api)} -> azure_pg_admin"), output);
            Assert.Contains(Accepted("L2", dbs, FnText, $"INHERIT membership {D(dbs)} -> azure_pg_admin"), output);
            Assert.Contains(Accepted("L3", "azure_pg_admin", FnText, L3How), output);
        });
    }

    [Fact]
    public async Task OptionB_WrongName_AnotherAzurePgAdminMember_Fails_EvenWhenNamed()
    {
        // H1: another direct INHERIT member of azure_pg_admin is never L1/L2, even when a -v names it.
        var db = await DatabaseAsync();
        var other = NewRole("oth");
        await WithOptionBAsync(db, [ApiName, other], "", "", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(ApiName)} {DbScripts(other)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"-v db_scripts_login={other} differs from c_optb_db_scripts_login={D(DbsName)}", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz(other)}", output);
            Assert.DoesNotContain($"accepted: {other} ", output);
            Assert.Contains(Accepted("L1", ApiName, FnText, $"INHERIT membership {D(ApiName)} -> azure_pg_admin"), output);
        });
    }

    [Fact]
    public async Task OptionB_TestOverrides_AreInert_OutsideTestMode()
    {
        // M1: a NON-superuser session with arggon.check_ci=1 and all three test overrides set behaves
        // as if they were unset: the hard-coded expiry (2026-11-26) and the real ART date apply, not the
        // override (2026-11-30), and there is no L3 simulation.
        // dex_x's direct grant makes both runs FAIL, so the difference is only option B.
        var db = await DatabaseAsync();
        var runner = NewRole("run");
        var x = NewRole("x");
        await WithOptionBAsync(db, [ApiName, DbsName, runner, x], $"GRANT EXECUTE ON FUNCTION {Fn} TO {x}; GRANT pg_read_all_data TO {runner};",
            $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {x};", m57: true, async () =>
            {
                var (suExit, su) = await RunCheckAsync(db, OptB());
                Assert.True(suExit == 3, su);
                Assert.Contains("option B accepted by Gonzalo", su);
                Assert.Contains(Accepted("L3", "azure_pg_admin", FnText, L3How), su);

                var (exit, output) = await RunCheckAsync(db, OptB(), user: runner);
                Assert.True(exit == 3, output);
                // Accepted header before 2026-11-27 ART, EXPIRED warning after: both name the hard-coded date.
                Assert.Contains("c_dayc_expiry 2026-11-26", output);
                Assert.DoesNotContain($"c_dayc_expiry {Expiry}", output);
                Assert.DoesNotContain("option B L3", output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by {x} via direct proacl entry {Rule}", output);
                Assert.DoesNotContain("azure_pg_admin via an unresolved path", output);
            });
    }

    [Fact]
    public async Task OptionB_RunnerWithoutSelectOnHistory_SeesM57Absent_IsInert()
    {
        // Reviewer L1 (#1294 @3be1c510, check-app-role.sql ~:664): a non-superuser runner that cannot
        // SELECT __EFMigrationsHistory must not ERROR on the lookup; M57 counts as absent, so option B
        // is inert (WARNING, nothing accepted) even though M57 IS recorded. A non-superuser gets no L3
        // simulation, so vanilla PG has no azure_pg_admin path here and the run passes (exit 0) with the
        // WARNING; the FAIL-with-reason side is covered by OptionB_M57Absent_Fails.
        // Non-superuser = real ART date and the hard-coded expiry; after 2026-11-26 ART the EXPIRED branch
        // fires before the lookup, which is equally inert, so both outcomes are asserted as inert.
        var db = await DatabaseAsync();
        var runner = NewRole("run");
        await WithOptionBAsync(db, [ApiName, DbsName, runner], $"REVOKE ALL ON TABLE \"__EFMigrationsHistory\" FROM {runner};", "SELECT 1;", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, OptB(), user: runner);
            Assert.True(exit == 0, output);
            Assert.Contains("app role check passed", output);
            Assert.DoesNotContain("permission denied", output);
            Assert.DoesNotContain("option B accepted by Gonzalo", output);
            Assert.DoesNotContain("option B L", output);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "America/Argentina/Buenos_Aires"));
            Assert.Contains(today <= new DateOnly(2026, 11, 26)
                ? "WARNING:  strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL"
                : "WARNING:  strict DEFINER EXECUTE: option B exception EXPIRED", output);
        });
    }

    [Fact]
    public async Task OptionB_RealAzureShape_FromTheClone_IsAccepted_AndRehearsalAdminFails()
    {
        // As close to the B-0b clone as vanilla PG allows (rh-b0b r4/r6, DevOps q7):
        //  - api / db_scripts: direct members of azure_pg_admin with admin/inherit/set t/t/t, grantor
        //    azuresu (here the bootstrap superuser postgres, which is what azuresu is on Azure), and CREATEROLE;
        //  - azure_pg_admin: member of pg_* roles (t/t/t, grantor azuresu), no edge to the owner or
        //    arggon_app, no ACL entry; its implicit EXECUTE and USAGE are the emulated part;
        //  - the owner: the LOGIN migrator, with its admin-only membership in arggon_app and its own
        //    t/t/t membership in azure_pg_admin (rh-q7 12h); pg_has_role(azure_pg_admin, owner /
        //    arggon_app, USAGE/SET) = t with no member edge (rh-q7 12f) is the emulated part;
        //  - rehearsaladmin: azure_pg_admin t/t/t and the migrator f/t/t (must FAIL).
        var db = await DatabaseAsync();
        const string mig = "github-actions-arggonstores";
        await WithRolesAsync(db, [mig, ApiName, DbsName, "rehearsaladmin"], ["azure_pg_admin"],
            $"GRANT pg_monitor, pg_read_all_data, pg_write_all_data, pg_signal_backend, pg_read_all_settings TO azure_pg_admin WITH ADMIN TRUE, INHERIT TRUE, SET TRUE; "
            + $"ALTER ROLE {Q(ApiName)} CREATEROLE; ALTER ROLE {Q(DbsName)} CREATEROLE; "
            + $"GRANT azure_pg_admin TO {Q(ApiName)}, {Q(DbsName)}, rehearsaladmin WITH ADMIN TRUE, INHERIT TRUE, SET TRUE; "
            + $"GRANT arggon_app TO {Q(mig)} WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; "
            + $"GRANT azure_pg_admin TO {Q(mig)} WITH ADMIN TRUE, INHERIT TRUE, SET TRUE; "
            + $"ALTER FUNCTION {Fn} OWNER TO {Q(mig)}; "
            + $"GRANT {Q(mig)} TO rehearsaladmin WITH INHERIT TRUE, SET TRUE; "
            + $"INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('{M57}', '10.0.0');",
            $"ALTER FUNCTION {Fn} OWNER TO postgres; REVOKE arggon_app FROM {Q(mig)} CASCADE; "
            + $"DELETE FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{M57}';",
            async () =>
            {
                var (exit, output) = await RunCheckAsync(db, $"{OptB()} -v migrator={mig} {Api(ApiName)} {DbScripts(DbsName)}");
                Assert.True(exit == 3, output);
                Assert.Contains(Accepted("L1", ApiName, FnText, $"INHERIT membership {D(ApiName)} -> azure_pg_admin"), output);
                Assert.Contains(Accepted("L2", DbsName, FnText, $"INHERIT membership {D(DbsName)} -> azure_pg_admin"), output);
                Assert.Contains(Accepted("L3", "azure_pg_admin", FnText, L3How), output);
                Assert.Equal(30, output.Split('\n').Count(l => l.Contains("strict DEFINER EXECUTE: option B L", StringComparison.Ordinal)));
                Assert.DoesNotContain($"is executable by {D(ApiName)} ", output);
                Assert.DoesNotContain($"is executable by {D(DbsName)} ", output);
                Assert.DoesNotContain("is executable by azure_pg_admin ", output);
                Assert.Contains($"SECURITY DEFINER {FnText} is executable by rehearsaladmin via ", output);
                Assert.DoesNotContain("accepted: rehearsaladmin", output);
                // R-D2 (#1286) coexists with option B: the DevOps real-Azure probe on a base without
                // R-D2 failed every helper with "owner ... can LOGIN". The -v migrator owner is accepted.
                Assert.Contains($"R-D2: SECURITY DEFINER helper public.purge_state_transition(uuid, text, text, text, uuid) owner {D(mig)} can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3", output);
                Assert.DoesNotContain("can LOGIN (must be NOLOGIN)", output);

                // Without -v migrator the same LOGIN owner is not exempt.
                var (exitNoMig, noMig) = await RunCheckAsync(db, $"{OptB()} {Api(ApiName)} {DbScripts(DbsName)}");
                Assert.True(exitNoMig == 3, noMig);
                Assert.Contains($"SECURITY DEFINER helper {FnText} owner {D(mig)} can LOGIN (must be NOLOGIN)", noMig);
                Assert.DoesNotContain("R-D2: SECURITY DEFINER helper", noMig);
            });
    }

    [Fact]
    public async Task OptionB_L1_WithASecondPath_Fails()
    {
        // L1 is role + path: the api login's own direct ACL entry is not via azure_pg_admin.
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api], $"GRANT EXECUTE ON FUNCTION {Fn} TO {D(api)};", $"REVOKE EXECUTE ON FUNCTION {Fn} FROM {D(api)};", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} is executable by {D(api)} via SET ROLE membership {D(api)} -> azure_pg_admin (azure_pg_admin can EXECUTE) | direct proacl entry {Rule}", output);
            Assert.DoesNotContain($"option B L1 accepted: {D(api)} on {FnText} ", output);
        });
    }

    [Fact]
    public async Task OptionB_L3_WithAMembershipIntoArggonApp_Fails()
    {
        // L3 requires no pg_auth_members edge from azure_pg_admin to the owner or arggon_app.
        var db = await DatabaseAsync();
        var api = ApiName;
        await WithOptionBAsync(db, [api], "GRANT arggon_app TO azure_pg_admin WITH INHERIT FALSE, SET FALSE;", "REVOKE arggon_app FROM azure_pg_admin;", m57: true, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"{OptB()} {Api(api)}");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER {FnText} {AzUnresolved}", output);
            Assert.Contains($"SECURITY DEFINER {FnText} {ViaAz(api)}", output);
            Assert.DoesNotContain("option B L", output);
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
            foreach (var sql in new[] { cleanup }.Where(c => c.Length > 0).Concat(logins.Concat(groups).Select(r => $"DROP OWNED BY {Q(r)}; DROP ROLE IF EXISTS {Q(r)};")))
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
            // Known baseline: M57 absent. Dev ships M57 (#1292), so MigrateAsync may record it; the
            // option B tests add and remove the M57 history row themselves (m57: true/false), so a
            // migrated row would collide (23505) and make M57-absent cases depend on test order.
            await context.Database.ExecuteSqlRawAsync(
                $"DELETE FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{M57}';");
            _db = name;
            return name;
        }
        finally
        {
            DbGate.Release();
        }
    }

    private static async Task<(long Exit, string Output)> RunCheckAsync(string db, string vars, string user = "postgres")
    {
        var container = CheckAppRoleCluster.Container;
        var path = $"/tmp/{Guid.NewGuid():N}-check-app-role.sql";
        await container.CopyAsync(await File.ReadAllBytesAsync(ScriptPath()), path);
        var cmd = $"psql -U \"{user}\" -d {db} -X {Ci} {vars} -f {path}";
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
