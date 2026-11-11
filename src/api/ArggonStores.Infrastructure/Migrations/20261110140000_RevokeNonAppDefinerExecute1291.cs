using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1291 step 1 (Security P1): the API login must not EXECUTE the 10 R-D2 SECURITY DEFINER
    /// helpers. Root cause: the D1 owner transfer (2026-10-27) set
    /// <c>ALTER DEFAULT PRIVILEGES FOR ROLE &lt;migrator&gt; IN SCHEMA public GRANT EXECUTE ON FUNCTIONS
    /// TO &lt;api login&gt;</c>, so every function the migrator created, including the helpers, got a
    /// direct EXECUTE entry for the API login (no migration grants it).
    /// <list type="number">
    /// <item>For exactly the 10 helpers (matched by regprocedure): revoke EXECUTE from every grantee
    /// except the owner and <c>arggon_app</c>, PUBLIC included. No role name is hardcoded: grantees
    /// come from <c>aclexplode(proacl)</c>. RESTRICT, so a re-granted chain errors instead of being
    /// dropped silently. Any ACL entry left afterwards (a grant by another grantor) raises.</item>
    /// <item>Effective-only paths (<c>has_function_privilege</c> through a membership, e.g.
    /// <c>azure_pg_admin</c> on Azure, or a member of <c>arggon_app</c>) can't be revoked here: one
    /// WARNING per role and function naming the path (inherit chain, role-admin/CREATEROLE or
    /// unknown) plus a summary NOTICE. The hard stop is P07 / check-app-role right after this
    /// migration, which no flag downgrades. Leftover ACL entries (direct or PUBLIC) and leftover
    /// function default ACL entries always raise.</item>
    /// <item>Function default privileges of <c>current_user</c> (the migrator): revoke EXECUTE ON
    /// FUNCTIONS from every grantee except <c>arggon_app</c> (PUBLIC, the built-in default, untouched),
    /// so later functions get no API entry. Table and sequence default privileges are NOT touched:
    /// the app still runs as the API login until PR-B, which removes them.</item>
    /// </list>
    /// Must run as the helpers' owner (or a role that inherits it) and the defaclrole (the migrator;
    /// it is both before PR-B). Idempotent:
    /// a re-run finds nothing and prints "nothing to" NOTICEs. Down is a documented no-op.
    /// Parent: 20261110013000_BackfillLegacyReceiverCuitMissingHooks1259 (last in W4, Day C).
    /// </summary>
    public partial class RevokeNonAppDefinerExecute1291 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DO $m57a$
                DECLARE
                    v_sigs text[] := ARRAY[
                        'public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)',
                        'public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)',
                        'public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)',
                        'public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)',
                        'public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)',
                        'public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone)',
                        'public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid)',
                        'public.purge_state_transition(uuid,text,text,text,uuid)',
                        'public.subscription_constancia_release_legal_hold(uuid,text,uuid)',
                        'public.subscription_constancia_retention_audit()'];
                    v_me   oid := (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = current_user);
                    v_app  oid := pg_catalog.to_regrole('arggon_app');
                    v_sig  text;
                    v_fn   regprocedure;
                    v_own  oid;
                    v_def  boolean;
                    r      record;
                    v_n    int := 0;
                    v_eff  int := 0;
                    v_left text;
                    v_path text;
                BEGIN
                    FOREACH v_sig IN ARRAY v_sigs LOOP
                        v_fn := pg_catalog.to_regprocedure(v_sig);
                        IF v_fn IS NULL THEN
                            RAISE EXCEPTION '#1291: % does not exist (must run after every helper migration)', v_sig;
                        END IF;
                        SELECT p.proowner, p.prosecdef INTO v_own, v_def FROM pg_catalog.pg_proc p WHERE p.oid = v_fn;
                        IF NOT v_def THEN
                            RAISE EXCEPTION '#1291: % is not SECURITY DEFINER', v_fn;
                        END IF;
                        IF v_own <> v_me AND NOT pg_catalog.pg_has_role(v_me, v_own, 'USAGE') THEN
                            RAISE EXCEPTION '#1291: % is owned by %; current_user % is neither the owner nor inherits it',
                                v_fn, pg_catalog.pg_get_userbyid(v_own), current_user;
                        END IF;

                        FOR r IN
                            SELECT DISTINCT a.grantee
                            FROM pg_catalog.pg_proc p,
                                 LATERAL pg_catalog.aclexplode(coalesce(p.proacl, pg_catalog.acldefault('f', p.proowner))) a
                            WHERE p.oid = v_fn AND a.privilege_type = 'EXECUTE'
                              AND a.grantee <> p.proowner
                              AND a.grantee IS DISTINCT FROM v_app
                            ORDER BY a.grantee
                        LOOP
                            IF r.grantee = 0 THEN
                                EXECUTE pg_catalog.format('REVOKE EXECUTE ON FUNCTION %s FROM PUBLIC', v_fn);
                                RAISE NOTICE '#1291 revoked EXECUTE on % from PUBLIC', v_fn;
                            ELSE
                                EXECUTE pg_catalog.format('REVOKE EXECUTE ON FUNCTION %s FROM %I', v_fn,
                                    pg_catalog.pg_get_userbyid(r.grantee));
                                RAISE NOTICE '#1291 revoked EXECUTE on % from %', v_fn, pg_catalog.pg_get_userbyid(r.grantee);
                            END IF;
                            v_n := v_n + 1;
                        END LOOP;

                        -- Leftover ACL entries (direct or PUBLIC): granted by someone other than the owner.
                        SELECT pg_catalog.string_agg(pg_catalog.format('%s (grantor %s)',
                                   CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(a.grantee)::text END,
                                   pg_catalog.pg_get_userbyid(a.grantor)), ', ')
                          INTO v_left
                          FROM pg_catalog.pg_proc p,
                               LATERAL pg_catalog.aclexplode(coalesce(p.proacl, pg_catalog.acldefault('f', p.proowner))) a
                         WHERE p.oid = v_fn AND a.privilege_type = 'EXECUTE'
                           AND a.grantee <> p.proowner AND a.grantee IS DISTINCT FROM v_app;
                        IF v_left IS NOT NULL THEN
                            RAISE EXCEPTION '#1291: % still grants EXECUTE to %; not revocable by the owner', v_fn, v_left;
                        END IF;

                        -- Effective-only paths (Security, #1291): every non-superuser role except the owner and
                        -- arggon_app that can still EXECUTE with no ACL entry of its own (leftover entries raised
                        -- above). A migration can't revoke these (e.g. azure_pg_admin on Azure), so each is a
                        -- WARNING that names the role, the function and the path; the hard stop is P07 /
                        -- check-app-role right after this migration (they can't be downgraded).
                        FOR r IN
                            SELECT ro.oid, ro.rolname
                            FROM pg_catalog.pg_roles ro
                            WHERE NOT ro.rolsuper
                              AND ro.oid <> v_own
                              AND ro.oid IS DISTINCT FROM v_app
                              AND pg_catalog.has_function_privilege(ro.oid, v_fn, 'EXECUTE')
                            ORDER BY ro.rolname
                        LOOP
                            WITH RECURSIVE chain(cur, path) AS (
                                SELECT r.oid, ARRAY[r.oid]
                                UNION ALL
                                SELECT m.roleid, c.path || m.roleid
                                FROM pg_catalog.pg_auth_members m
                                JOIN chain c ON m.member = c.cur
                                WHERE m.inherit_option AND m.roleid <> ALL (c.path)
                            )
                            SELECT 'membership inherit chain ' || (
                                       SELECT pg_catalog.string_agg(pg_catalog.quote_ident(pg_catalog.pg_get_userbyid(u.x)), ' -> ' ORDER BY u.o)
                                       FROM unnest(c.path) WITH ORDINALITY AS u(x, o))
                                   || CASE WHEN c.cur = v_own THEN ' (function owner)' ELSE ' (EXECUTE grantee)' END
                              INTO v_path
                              FROM chain c
                             WHERE pg_catalog.cardinality(c.path) > 1
                               AND (c.cur = v_own
                                    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p,
                                                    LATERAL pg_catalog.aclexplode(p.proacl) a
                                               WHERE p.oid = v_fn AND a.privilege_type = 'EXECUTE'
                                                 AND a.grantee = c.cur))
                             ORDER BY pg_catalog.cardinality(c.path)
                             LIMIT 1;
                            IF v_path IS NULL THEN
                                v_path := CASE WHEN pg_catalog.pg_has_role(r.oid, v_own, 'USAGE')
                                               THEN pg_catalog.format('role-admin/CREATEROLE (privileges of owner %I without an inherit chain)',
                                                    pg_catalog.pg_get_userbyid(v_own))
                                               ELSE 'unknown' END;
                            END IF;
                            v_eff := v_eff + 1;
                            RAISE WARNING '#1291: role % can still EXECUTE % with no ACL entry; path: %. Not revocable here; P07 and check-app-role must FAIL on it',
                                r.rolname, v_fn, v_path;
                        END LOOP;
                    END LOOP;

                    IF v_n = 0 THEN
                        RAISE NOTICE '#1291: no non-owner/non-arggon_app EXECUTE on the 10 DEFINER helpers (nothing to revoke)';
                    END IF;
                    RAISE NOTICE '#1291: % ACL entries revoked; % effective-only role/function paths remain (WARNINGs above)', v_n, v_eff;
                END
                $m57a$;
                """);

            migrationBuilder.Sql(
                """
                DO $m57b$
                DECLARE
                    v_me  oid := (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = current_user);
                    v_app oid := pg_catalog.to_regrole('arggon_app');
                    r     record;
                    v_n   int := 0;
                BEGIN
                    FOR r IN
                        SELECT DISTINCT d.defaclnamespace AS nsp, a.grantee
                        FROM pg_catalog.pg_default_acl d, LATERAL pg_catalog.aclexplode(d.defaclacl) a
                        WHERE d.defaclrole = v_me
                          AND d.defaclobjtype = 'f'
                          AND a.grantee <> v_me
                          AND a.grantee <> 0
                          AND a.grantee IS DISTINCT FROM v_app
                        ORDER BY 1, 2
                    LOOP
                        EXECUTE pg_catalog.format('ALTER DEFAULT PRIVILEGES FOR ROLE %I%s REVOKE EXECUTE ON FUNCTIONS FROM %I',
                            current_user,
                            CASE WHEN r.nsp = 0 THEN '' ELSE pg_catalog.format(' IN SCHEMA %I', r.nsp::regnamespace::text) END,
                            pg_catalog.pg_get_userbyid(r.grantee));
                        RAISE NOTICE '#1291 removed default EXECUTE on FUNCTIONS (schema %) for %',
                            CASE WHEN r.nsp = 0 THEN '(all)' ELSE r.nsp::regnamespace::text END,
                            pg_catalog.pg_get_userbyid(r.grantee);
                        v_n := v_n + 1;
                    END LOOP;
                    IF EXISTS (SELECT 1 FROM pg_catalog.pg_default_acl d, LATERAL pg_catalog.aclexplode(d.defaclacl) a
                               WHERE d.defaclrole = v_me AND d.defaclobjtype = 'f'
                                 AND a.grantee NOT IN (v_me, 0) AND a.grantee IS DISTINCT FROM v_app) THEN
                        RAISE EXCEPTION '#1291: function default privileges for % still grant to a non-arggon_app role', current_user;
                    END IF;
                    IF v_n = 0 THEN
                        RAISE NOTICE '#1291: no function default privileges to remove';
                    END IF;
                END
                $m57b$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Documented no-op (#1291). The pre-state, a direct EXECUTE grant on the DEFINER helpers
            // and a function default ACL for the per-environment API login, was never created by a
            // migration, is a Security P1 finding, and its grantee name differs per environment.
            // Restoring it would recreate the finding. W4 rollback passes through unchanged; the
            // helpers' own Downs drop or replace them.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("SELECT 1;");
        }
    }
}
