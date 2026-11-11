using System.Text;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using CheckAppRoleCluster = ArggonStores.Tests.Common.IsolatedPostgreSqlCluster<ArggonStores.Tests.Common.CheckAppRoleClusterKey>;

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
public class CheckAppRoleAdminMembershipTests : IClassFixture<IsolatedPostgreSqlClusterLease<CheckAppRoleClusterKey>>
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

    // ---- R-D2 / G-2: temporary SECURITY DEFINER owner exception (Security, release plan §9 b-prime) ----

    /// <summary>
    /// The exact identity of every SECURITY DEFINER function the migrations create, as
    /// <c>p.oid::regprocedure</c> text with <c>search_path=pg_catalog</c>. Same list as the script's
    /// <c>v_rd2_helpers</c>.
    /// </summary>
    private static readonly string[] RD2Helpers =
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

    [Fact]
    public async Task RD2_MigrationsCreateExactlyTheTenNamedDefinerHelpers()
    {
        var db = await DatabaseAsync();
        await using var conn = await OpenAsync(db);
        await ExecAsync(conn, "SET search_path = pg_catalog;");
        var actual = new List<string>();
        await using (var cmd = new NpgsqlCommand(
            "SELECT p.oid::regprocedure::text FROM pg_proc p WHERE p.prosecdef AND p.pronamespace = 'public'::regnamespace ORDER BY 1", conn))
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                actual.Add(reader.GetString(0));
            }
        }

        Assert.Equal(RD2Helpers.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        var script = await File.ReadAllTextAsync(ScriptPath());
        Assert.All(RD2Helpers, sig => Assert.Contains($"'{sig}'", script, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RD2_TenHelpersOwnedByLoginMigrator_Pass_WithExemptNotices()
    {
        var db = await DatabaseAsync();
        var mig = $"car-mig-{Guid.NewGuid():N}"[..20]; // hyphenated like github-actions-arggonstores
        await WithRolesAsync(db, [mig], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 0, output);
            Assert.Contains("app role check passed", output);
            Assert.Contains($"R-D2 SECURITY DEFINER owner exception active: 10 of 10 named helpers owned by the LOGIN migrator {PgQuoteIdent(mig)}, temporary until the NOLOGIN owner D3", output);
            Assert.Equal(10, CountOf(output, "accepted only as the -v migrator, temporary until the NOLOGIN owner D3"));
            Assert.Contains($"R-D2: SECURITY DEFINER helper public.purge_state_ensure_pending(uuid, timestamp with time zone, timestamp with time zone) owner {PgQuoteIdent(mig)} can LOGIN", output);
            Assert.DoesNotContain("can LOGIN (must be NOLOGIN)", output);
        }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-v migrator=")]
    public async Task RD2_EmptyOrMissingMigrator_NeverExempt(string vars)
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, vars);
            Assert.True(exit == 3, output);
            Assert.Equal(10, CountOf(output, $"owner {mig} can LOGIN (must be NOLOGIN)"));
            Assert.DoesNotContain("exception active", output);
        }));
    }

    [Fact]
    public async Task RD2_TenHelpersOwnedByAnotherLoginRole_Fail()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var other = NewRole("oth");
        await WithRolesAsync(db, [mig, other], "", () => WithDefinerOwnersAsync(db, other, null, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 3, output);
            Assert.Equal(10, CountOf(output, $"owner {other} can LOGIN (must be NOLOGIN)"));
            Assert.DoesNotContain("exception active", output);
        }));
    }

    [Fact]
    public async Task RD2_OneOfTheTenOwnedByAnotherLoginRole_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var other = NewRole("oth");
        await WithRolesAsync(db, [mig, other], "", () => WithDefinerOwnersAsync(db, mig, other, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
            Assert.True(exit == 3, output);
            Assert.Contains($"SECURITY DEFINER helper public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) owner {other} can LOGIN (must be NOLOGIN)", output);
            Assert.Equal(1, CountOf(output, "can LOGIN (must be NOLOGIN)"));
        }));
    }

    [Fact]
    public async Task RD2_SuperuserOwner_FailsOutsideCi_EvenAsMigrator()
    {
        // P3 is kept: a superuser DEFINER owner fails outside CI. The check runs as a
        // non-superuser (as in prod) and without arggon.check_ci.
        var db = await DatabaseAsync();
        var sup = NewRole("sup");
        var checker = NewRole("chk");
        await WithRolesAsync(db, [sup, checker], $"ALTER ROLE {sup} SUPERUSER;", () => WithDefinerOwnersAsync(db, sup, null, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={sup}", checker, ci: false);
            Assert.True(exit == 3, output);
            Assert.Equal(10, CountOf(output, $"owner {sup} is a superuser (forbidden outside CI)"));
            Assert.DoesNotContain("exception active", output);
        }));
    }

    [Fact]
    public async Task RD2_LoginMigratorOwner_PassesAsNonSuperuserOutsideCi()
    {
        // The prod shape: non-superuser session, no arggon.check_ci, LOGIN migrator owns the 10.
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var checker = NewRole("chk");
        await WithRolesAsync(db, [mig, checker], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}", checker, ci: false);
            Assert.True(exit == 0, output);
            Assert.Contains("exception active: 10 of 10", output);
        }));
    }

    [Fact]
    public async Task RD2_EleventhDefinerOwnedByMigrator_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var fn = $"car_extra_{Guid.NewGuid():N}"[..24];
        await WithRolesAsync(db, [mig], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            await using var conn = await OpenAsync(db);
            await ExecAsync(conn,
                $"CREATE FUNCTION public.{fn}() RETURNS int LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, public AS 'SELECT 1'; " +
                $"REVOKE ALL ON FUNCTION public.{fn}() FROM PUBLIC; ALTER FUNCTION public.{fn}() OWNER TO {mig};");
            try
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER function public.{fn} (owner {mig})", output);
                Assert.Contains($"SECURITY DEFINER helper public.{fn}() owner {mig} can LOGIN (must be NOLOGIN)", output);
            }
            finally
            {
                await ExecAsync(conn, $"DROP FUNCTION public.{fn}();");
            }
        }));
    }

    [Fact]
    public async Task RD2_NamedHelperWithDifferentSignature_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        await WithRolesAsync(db, [mig], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            await using var conn = await OpenAsync(db);
            await ExecAsync(conn,
                "CREATE FUNCTION public.purge_state_transition(uuid) RETURNS int LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, public AS 'SELECT 1'; " +
                "REVOKE ALL ON FUNCTION public.purge_state_transition(uuid) FROM PUBLIC; GRANT EXECUTE ON FUNCTION public.purge_state_transition(uuid) TO arggon_app; " +
                $"ALTER FUNCTION public.purge_state_transition(uuid) OWNER TO {mig};");
            try
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(exit == 3, output);
                Assert.Contains($"SECURITY DEFINER helper public.purge_state_transition(uuid) owner {mig} can LOGIN (must be NOLOGIN)", output);
                Assert.Equal(1, CountOf(output, "can LOGIN (must be NOLOGIN)"));
            }
            finally
            {
                await ExecAsync(conn, "DROP FUNCTION public.purge_state_transition(uuid);");
            }
        }));
    }

    [Fact]
    public async Task RD2_ExemptHelperExecutableByPublic_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        const string sig = "public.purge_state_transition(uuid,text,text,text,uuid)";
        await WithRolesAsync(db, [mig], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            await using var conn = await OpenAsync(db);
            await ExecAsync(conn, $"GRANT EXECUTE ON FUNCTION {sig} TO PUBLIC;");
            try
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(exit == 3, output);
                Assert.Contains("SECURITY DEFINER helper public.purge_state_transition is executable by PUBLIC", output);
                Assert.DoesNotContain("can LOGIN (must be NOLOGIN)", output);
            }
            finally
            {
                await ExecAsync(conn, $"REVOKE EXECUTE ON FUNCTION {sig} FROM PUBLIC;");
            }
        }));
    }

    [Fact]
    public async Task RD2_ExemptHelperWithoutPinnedSearchPath_Fails()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        const string sig = "public.purge_state_transition(uuid,text,text,text,uuid)";
        await WithRolesAsync(db, [mig], "", () => WithDefinerOwnersAsync(db, mig, null, async () =>
        {
            await using var conn = await OpenAsync(db);
            string original;
            await using (var cmd = new NpgsqlCommand(
                $"SELECT substr(c, length('search_path=') + 1) FROM pg_proc p, unnest(p.proconfig) c WHERE p.oid = '{sig}'::regprocedure AND c LIKE 'search_path=%'", conn))
            {
                original = (string)(await cmd.ExecuteScalarAsync())!;
            }

            await ExecAsync(conn, $"ALTER FUNCTION {sig} RESET search_path;");
            try
            {
                var (exit, output) = await RunCheckAsync(db, $"-v migrator={mig}");
                Assert.True(exit == 3, output);
                Assert.Contains("SECURITY DEFINER helper public.purge_state_transition missing pinned search_path", output);
                Assert.DoesNotContain("can LOGIN (must be NOLOGIN)", output);
            }
            finally
            {
                await ExecAsync(conn, $"ALTER FUNCTION {sig} SET search_path = {original};");
            }
        }));
    }

    [Fact]
    public async Task RD2_NologinOwner_StillPasses_WithoutException()
    {
        var db = await DatabaseAsync();
        var mig = NewRole("mig");
        var owner = NewRole("own");
        await WithRolesAsync(db, [mig, owner], $"ALTER ROLE {owner} NOLOGIN;", () => WithDefinerOwnersAsync(db, owner, null, async () =>
        {
            foreach (var vars in new[] { $"-v migrator={mig}", "" })
            {
                var (exit, output) = await RunCheckAsync(db, vars);
                Assert.True(exit == 0, output);
                Assert.Contains("app role check passed", output);
                Assert.DoesNotContain("R-D2", output);
            }
        }));
    }

    /// <summary>
    /// Reassigns the 10 DEFINER helpers to <paramref name="owner"/> (purge_authorization_mint to
    /// <paramref name="mintOwner"/> when given), then always back to postgres so the shared DB and
    /// DROP ROLE are unaffected.
    /// </summary>
    private static async Task WithDefinerOwnersAsync(string db, string owner, string? mintOwner, Func<Task> body)
    {
        await using var conn = await OpenAsync(db);
        try
        {
            foreach (var sig in RD2Helpers)
            {
                var to = mintOwner is not null && sig.StartsWith("public.purge_authorization_mint(", StringComparison.Ordinal) ? mintOwner : owner;
                await ExecAsync(conn, $"ALTER FUNCTION {sig} OWNER TO {QuoteIdent(to)};");
            }

            await body();
        }
        finally
        {
            foreach (var sig in RD2Helpers)
            {
                await ExecAsync(conn, $"ALTER FUNCTION {sig} OWNER TO postgres;");
            }
        }
    }

    private static int CountOf(string haystack, string needle)
    {
        var count = 0;
        for (var i = haystack.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = haystack.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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
            if (setup.Length > 0)
            {
                await ExecAsync(conn, setup);
            }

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

    private static Task<(long Exit, string Output)> RunCheckAsync(string db, string vars) =>
        RunCheckAsync(db, vars, "postgres", ci: true);

    private static async Task<(long Exit, string Output)> RunCheckAsync(string db, string vars, string user, bool ci)
    {
        var container = CheckAppRoleCluster.Container;
        var path = $"/tmp/{Guid.NewGuid():N}-check-app-role.sql";
        await container.CopyAsync(await File.ReadAllBytesAsync(ScriptPath()), path);
        // No -v ON_ERROR_STOP here: the script must set it itself.
        // Isolated cluster (#1290): no arggon_app member logins from other test classes, so the strict
        // DEFINER EXECUTE rule runs with nothing accepted, as on prod before PR-B.
        var cmd = $"psql -U '{user}' -d {db} -X {(ci ? Ci : "")} {vars} -f {path}";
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
