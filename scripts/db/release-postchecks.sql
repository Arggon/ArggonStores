-- release-postchecks.sql  —  master..dev release, READ-ONLY. Run as the MIGRATOR SP right after each day's last wave.
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v phase=dayA -f release-postchecks.sql   -- after W2 (head 20261024180000; 2026-11-12 wave release, historical)
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v phase=dayB -f release-postchecks.sql   -- post-deploy at the prod head (next release: 20261112151920, 0 pending migrations)
-- Then ALSO run (as documented in RELEASE-PLAN.md §8): scripts/db/check-app-role.sql and
-- scripts/db/d3-owner-checks.sql, and diff their failures against the expected-failure baseline.
-- Optional -v admin_set_role=<role> (P07x): owner-only SET admin exception, see check-app-role.sql.
-- P07x also applies the api_login guard with -v api_login (default api_identity-zte5gyclyjcfe).
-- P07x option B (#1291): L1/L2 hard-coded (c_optb_api_login / c_optb_db_scripts_login); -v api_login /
-- -v db_scripts_login are optional cross-checks that FAIL if they differ. c_dayc_expiry and both names
-- are copied from the release-commit check-app-role.sql by sync-optb-constants.sh (gen.sh); P07 defers to it.
-- Exits non-zero if any FAIL. Prints no secrets.
\set ON_ERROR_STOP 1
\if :{?phase}
\else
  \echo 'set -v phase=dayA or -v phase=dayB'
  \quit
\endif
\if :{?migrator}
\else
  \set migrator 'github-actions-arggonstores'
\endif
\if :{?api_login}
\else
  \set api_login 'api_identity-zte5gyclyjcfe'
\endif
\if :{?db_scripts_login}
\else
  \set db_scripts_login ''
\endif
\if :{?admin_set_role}
\else
  \set admin_set_role ''
\endif
/* Security P3-7: pin the session search_path BEFORE BEGIN; every pre-BEGIN call is pg_catalog-qualified */ SELECT pg_catalog.set_config('search_path', 'pg_catalog, public, pg_temp', false) AS sp, pg_catalog.set_config('rp.phase', :'phase', false) AS a, pg_catalog.set_config('rp.migrator', :'migrator', false) AS b,
       pg_catalog.set_config('rp.api', :'api_login', false) AS c,
       pg_catalog.set_config('rp.admin_set_role', :'admin_set_role', false) AS d,
       pg_catalog.set_config('rp.db_scripts_login', :'db_scripts_login', false) AS e \gset rp_
BEGIN READ ONLY;
SET LOCAL statement_timeout = '60s';
SET LOCAL lock_timeout = '2s';
SET LOCAL search_path = pg_catalog, public, pg_temp;  -- Security P3-1: fixed path for every unqualified name (e.g. P01 __EFMigrationsHistory)
SHOW search_path;
DO $rp$
DECLARE
  phase text := current_setting('rp.phase');
  migrator text := current_setting('rp.migrator');
  api text := current_setting('rp.api');
  expected text; last_mig text; fails text[] := '{}'; n bigint; r record;
  v_edge text; v_set_edge text; v_exec_search_path text; v_app_member text := ''; v_exec_problems text[]; v_msg text;  -- P07x strict (no app_member_execute before PR-B)
  v_admin text := current_setting('rp.admin_set_role'); v_admin_matched text[]; v_api_blocked text[];
  -- Option B constants (#1291). ONE source: the release-commit scripts/db/check-app-role.sql.
  -- These three lines are COPIED from it by sql/sync-optb-constants.sh (run by gen.sh), which
  -- fails if they are absent there; `sync-optb-constants.sh --check` fails if they differ. Never edit here.
    c_dayc_expiry CONSTANT date := DATE '2026-11-26';
  v_db_scripts text := current_setting('rp.db_scripts_login'); v_expiry date; v_today date; v_m57 boolean; v_optb boolean;
  v_optb_problems text[]; v_optb_lines text[]; v_optb_line text;  -- -v admin_set_role (clone: rehearsaladmin; prod: #1291 step 3 ops admin, never the api)
    c_optb_api_login CONSTANT name := 'api_identity-zte5gyclyjcfe';
    c_optb_db_scripts_login CONSTANT name := 'db_scripts_identity-zte5gyclyjcfe';
  v_optb_keys text[]; v_p07_deferred text[] := '{}'; v_p07_msgs text[] := '{}'; v_test_mode boolean; v_sim boolean; v_i int; v_line text;  -- P07 defers to P07x option B
BEGIN
  IF phase NOT IN ('dayA','dayB') THEN RAISE EXCEPTION 'phase must be dayA or dayB'; END IF;
  -- TESTS-ONLY (scratch proof, same rule as scripts/db/check-app-role.sql): the option B overrides
  -- arggon.check_test_platform_implicit / _dayc_expiry / _today are honored only with
  -- arggon.check_ci=1 in a SUPERUSER session. The kit runs as the non-superuser migrator on prod.
  v_test_mode := coalesce(current_setting('arggon.check_ci', true), '') = '1' AND current_setting('is_superuser') = 'on';
  v_sim := v_test_mode AND coalesce(current_setting('arggon.check_test_platform_implicit', true), '') = 'on';
  -- dayB = the next release's prod head. Re-derived 2026-11-13 from evidence: prod was at
  -- 20261110140000 (99 rows) and the 2026-11-12b deploy applied 4 forward-only migrations, so the
  -- head is 20261112151920 with 103 rows (measured: 103 non-Designer migration IDs through it).
  expected := CASE phase WHEN 'dayA' THEN '20261024180000_AddAppDbRole' ELSE '20261112151920_SeedMerchantAgreementDpaDraft3' END;
  RAISE NOTICE 'INFO P00 phase=% user=% now_utc=%', phase, current_user, to_char(now() AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS"Z"');

  -- P01 history head
  SELECT max("MigrationId"), count(*) INTO last_mig, n FROM "__EFMigrationsHistory";
  IF last_mig IS DISTINCT FROM expected THEN fails := fails || 'P01 head'::text;
     RAISE NOTICE 'FAIL P01 head=% rows=% expected=%', last_mig, n, expected;
  ELSE RAISE NOTICE 'PASS P01 head=% rows=% (expected rows: dayA 45, dayB 103 if prod history == master)', last_mig, n; END IF;

  -- P02 invalid / not-ready indexes
  SELECT count(*) INTO n FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
   WHERE c.relnamespace='public'::regnamespace AND (NOT i.indisvalid OR NOT i.indisready);
  IF n>0 THEN fails := fails || 'P02 invalid indexes'::text; RAISE NOTICE 'FAIL P02 % invalid indexes', n;
     FOR r IN SELECT c.relname FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
               WHERE c.relnamespace='public'::regnamespace AND (NOT i.indisvalid OR NOT i.indisready) LOOP
       RAISE NOTICE '     %', r.relname; END LOOP;
  ELSE RAISE NOTICE 'PASS P02 no invalid indexes'; END IF;

  -- P03 every constraint validated (Harden->Validate pairs completed)
  SELECT count(*) INTO n FROM pg_constraint WHERE connamespace='public'::regnamespace AND NOT convalidated;
  IF n>0 THEN fails := fails || 'P03 NOT VALID constraints'::text; RAISE NOTICE 'FAIL P03 % NOT VALID constraints', n;
     FOR r IN SELECT conrelid::regclass t, conname FROM pg_constraint WHERE connamespace='public'::regnamespace AND NOT convalidated LOOP
       RAISE NOTICE '     %.%', r.t, r.conname; END LOOP;
  ELSE RAISE NOTICE 'PASS P03 all constraints validated'; END IF;

  -- P04 user triggers enabled (M49 DISABLE/ENABLE; #974 55000 runbook)
  SELECT count(*) INTO n FROM pg_trigger tg JOIN pg_class c ON c.oid=tg.tgrelid
   WHERE c.relnamespace='public'::regnamespace AND NOT tg.tgisinternal AND tg.tgenabled<>'O';
  IF n>0 THEN fails := fails || 'P04 triggers'::text; RAISE NOTICE 'FAIL P04 % user triggers not enabled', n;
  ELSE RAISE NOTICE 'PASS P04 all user triggers enabled (% user triggers)',
     (SELECT count(*) FROM pg_trigger tg JOIN pg_class c ON c.oid=tg.tgrelid WHERE c.relnamespace='public'::regnamespace AND NOT tg.tgisinternal); END IF;

  -- P05 ownership: nothing in public owned by a non-migrator role
  SELECT count(*) INTO n FROM (
     SELECT relowner o FROM pg_class WHERE relnamespace='public'::regnamespace AND relkind IN ('r','p','S','v','m')
     UNION ALL SELECT p.proowner FROM pg_proc p LEFT JOIN pg_depend d ON d.objid=p.oid AND d.deptype='e'
      WHERE p.pronamespace='public'::regnamespace AND d.objid IS NULL) x WHERE pg_get_userbyid(o)<>migrator;
  IF n>0 THEN fails := fails || 'P05 owners'::text; RAISE NOTICE 'FAIL P05 % public objects not owned by migrator', n;
  ELSE RAISE NOTICE 'PASS P05 all public objects owned by migrator'; END IF;

  -- P06 arggon_app shape and membership
  IF to_regrole('arggon_app') IS NULL THEN fails := fails || 'P06 arggon_app missing'::text; RAISE NOTICE 'FAIL P06 arggon_app missing';
  ELSE
     SELECT count(*) INTO n FROM pg_roles WHERE rolname='arggon_app' AND (rolcanlogin OR rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls);
     IF n>0 THEN fails := fails || 'P06 arggon_app elevated'::text; RAISE NOTICE 'FAIL P06 arggon_app LOGIN/elevated';
     ELSE RAISE NOTICE 'PASS P06 arggon_app NOLOGIN, no elevated attributes'; END IF;
     FOR r IN SELECT pg_get_userbyid(member) mem, admin_option a, inherit_option i, set_option s FROM pg_auth_members WHERE roleid='arggon_app'::regrole LOOP
        RAISE NOTICE 'INFO P06m member=% admin=% inherit=% set=%  (PG16: creator gets ADMIN-only membership)', r.mem, r.a, r.i, r.s; END LOOP;
     RAISE NOTICE 'INFO P06a api login % member of arggon_app (inherit)=% — expected false until PR-B unless decided otherwise',
        api, CASE WHEN to_regrole(api) IS NULL THEN NULL ELSE pg_has_role(api,'arggon_app','USAGE') END;
     SELECT count(*) INTO n FROM pg_default_acl WHERE defaclnamespace IN (0,'public'::regnamespace) AND defaclrole=to_regrole(migrator)
        AND EXISTS (SELECT 1 FROM aclexplode(defaclacl) a WHERE a.grantee='arggon_app'::regrole);
     IF n=0 THEN fails := fails || 'P06 default privileges'::text; RAISE NOTICE 'FAIL P06d no migrator default privileges for arggon_app';
     ELSE RAISE NOTICE 'PASS P06d migrator default privileges grant to arggon_app (% entries)', n; END IF;
     -- spot grants
     IF has_table_privilege('arggon_app','"Products"','SELECT') AND has_table_privilege('arggon_app','"OrderAttentionHistory"','INSERT')
        AND NOT has_table_privilege('arggon_app','"OrderAttentionHistory"','UPDATE')
        AND NOT has_table_privilege('arggon_app','"OrderAttentionHistory"','DELETE') THEN
        RAISE NOTICE 'PASS P06s arggon_app: SELECT Products, INSERT-only OrderAttentionHistory';
     ELSE fails := fails || 'P06 spot grants'::text; RAISE NOTICE 'FAIL P06s arggon_app spot grants wrong (Products SELECT / OrderAttentionHistory insert-only)'; END IF;
  END IF;

  -- P07 SECURITY DEFINER functions (Day B): owner, pinned search_path, no PUBLIC EXECUTE, who may execute
  -- Pin search_path for P07 (Security P3-1, same pin as P07x and check-app-role.sql): catalog names and
  -- regprocedure text must not depend on the caller's path. Restored right after the loop.
  v_exec_search_path := pg_catalog.current_setting('search_path');
  PERFORM pg_catalog.set_config('search_path', 'pg_catalog, pg_temp', true);
  FOR r IN SELECT p.oid::regprocedure fn, pg_get_userbyid(p.proowner) owner,
                  (SELECT rolcanlogin FROM pg_roles WHERE oid=p.proowner) owner_login,
                  coalesce(array_to_string(p.proconfig, ','),'') cfg,
                  has_function_privilege('public', p.oid, 'EXECUTE') pub,
                  CASE WHEN to_regrole(api) IS NULL THEN NULL
                       ELSE has_function_privilege(api, p.oid, 'EXECUTE')
                            -- tests-only emulation of azure_pg_admin's platform-implicit EXECUTE:
                            OR (v_sim AND to_regrole('azure_pg_admin') IS NOT NULL AND pg_has_role(api, 'azure_pg_admin', 'USAGE')) END api_exec,
                  p.oid fn_oid
             FROM pg_proc p WHERE p.pronamespace='public'::regnamespace AND p.prosecdef ORDER BY 1 LOOP
     IF r.pub OR r.cfg NOT LIKE '%search_path=%' THEN fails := fails || ('P07 '||r.fn::text);
        RAISE NOTICE 'FAIL P07 % public_exec=% api_exec=% config=%', r.fn, r.pub, r.api_exec, r.cfg;
     ELSIF coalesce(r.api_exec, false) THEN
        -- Option B (#1291): decided after P07x, from P07x's own option B result (same helper, same
        -- role = -v api_login, same path). Not accepted there => FAIL P07 exactly as before.
        v_p07_deferred := v_p07_deferred || (r.fn_oid::text);
        v_p07_msgs := v_p07_msgs || format('%s public_exec=%s api_exec=%s config=%s', r.fn, r.pub, r.api_exec, r.cfg);
     ELSE RAISE NOTICE 'PASS P07 % owner=% owner_login=% api_exec=% config=%', r.fn, r.owner, r.owner_login, r.api_exec, r.cfg; END IF;
  END LOOP;
  PERFORM pg_catalog.set_config('search_path', v_exec_search_path, true);

  -- P07x strict DEFINER EXECUTE (follow-up to #1286, same rule as scripts/db/check-app-role.sql
  -- on branch data/definer-execute-strict): only arggon_app and the owner may EXECUTE a DEFINER
  -- in public (superusers aside). Every other role FAILs with the function, the role and the path
  -- (direct proacl entry, PUBLIC, the inheriting membership chain, or a SET ROLE chain). Lab showed api_exec=f;
  -- the 2026-11-10 clone showed api_exec=t on all 10, so this FAILs on prod until that is fixed.
      -- Pin search_path for this block (Reviewer L2): catalog names and regprocedure text must not
    -- depend on the caller's search_path or on shadowing objects in public (output is
    -- schema-qualified: public.fn(args)). Restored right after; schema-qualified set_config.
    -- Option B gate (#1291, Gonzalo 2026-11-10 09:45 ART). The exception is live ONLY when
    -- c_dayc_expiry is set, today (ART) <= c_dayc_expiry, and M57 is recorded (in a history this
    -- session can SELECT). Otherwise inert: nothing accepted, every azure_pg_admin line FAILs as
    -- before; EXPIRED / M57-absent also RAISE WARNING and their reason rides on those FAILs only
    -- (same logic as check-app-role.sql @3be1c510). Test overrides (scratch proof only):
    -- arggon.check_test_dayc_expiry / _today / _platform_implicit, honored only with
    -- arggon.check_ci=1 in a superuser session (v_test_mode); prod runs as the non-superuser migrator.
    v_expiry := CASE WHEN v_test_mode AND coalesce(current_setting('arggon.check_test_dayc_expiry', true), '') <> ''
                     THEN CASE WHEN current_setting('arggon.check_test_dayc_expiry', true) = 'none' THEN NULL
                               ELSE current_setting('arggon.check_test_dayc_expiry', true)::date END
                     ELSE c_dayc_expiry END;
    v_today := CASE WHEN v_test_mode AND coalesce(current_setting('arggon.check_test_today', true), '') <> ''
                    THEN current_setting('arggon.check_test_today', true)::date
                    ELSE (now() AT TIME ZONE 'America/Argentina/Buenos_Aires')::date END;
    v_optb := false;
    v_optb_problems := ARRAY[]::text[];
    IF v_expiry IS NULL THEN
        RAISE NOTICE 'strict DEFINER EXECUTE: option B exception inert (c_dayc_expiry is NULL); azure_pg_admin lines FAIL';
    ELSIF v_today > v_expiry THEN
        v_optb_problems := v_optb_problems || format('option B exception EXPIRED: today %s is after c_dayc_expiry %s (Day C + 14 days); a new acceptance from Gonzalo is required', v_today, v_expiry);
        RAISE WARNING 'strict DEFINER EXECUTE: option B exception EXPIRED (today % > c_dayc_expiry %); inert, azure_pg_admin lines FAIL', v_today, v_expiry;
    ELSE
        IF pg_catalog.to_regclass('public."__EFMigrationsHistory"') IS NOT NULL
           AND pg_catalog.has_table_privilege(pg_catalog.to_regclass('public."__EFMigrationsHistory"'), 'SELECT') THEN
            EXECUTE 'SELECT EXISTS (SELECT 1 FROM public."__EFMigrationsHistory" WHERE "MigrationId" = $1)'
                USING '20261110140000_RevokeNonAppDefinerExecute1291' INTO v_m57;
        END IF;
        IF NOT coalesce(v_m57, false) THEN
            v_optb_problems := v_optb_problems || 'option B exception requires migration 20261110140000_RevokeNonAppDefinerExecute1291 (M57) in __EFMigrationsHistory; it is absent'::text;
            RAISE WARNING 'strict DEFINER EXECUTE: option B exception requires M57 in __EFMigrationsHistory (absent); inert, azure_pg_admin lines FAIL';
        ELSE
            v_optb := true;
            RAISE NOTICE 'strict DEFINER EXECUTE: option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291); expires at step 3 completion or Day C + 14 days, whichever is first (c_dayc_expiry %)', v_expiry;
        END IF;
    END IF;
    v_exec_search_path := pg_catalog.current_setting('search_path');
    PERFORM pg_catalog.set_config('search_path', 'pg_catalog, pg_temp', true);
    v_edge := CASE WHEN current_setting('server_version_num')::int >= 160000
                   THEN 'm.inherit_option' ELSE 'mr.rolinherit' END;
    v_set_edge := CASE WHEN current_setting('server_version_num')::int >= 160000
                       THEN 'm.set_option' ELSE 'true' END;
    EXECUTE format($exec$
        WITH RECURSIVE
        defs AS (
            SELECT p.oid, p.oid::regprocedure::text AS fn, p.proowner,
                   coalesce(p.proacl, acldefault('f', p.proowner)) AS acl
            FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace AND p.prosecdef
        ),
        acl AS (
            SELECT d.oid, a.grantee
            FROM defs d CROSS JOIN LATERAL aclexplode(d.acl) a
            WHERE a.privilege_type = 'EXECUTE'
        ),
        edges AS (
            SELECT m.member, m.roleid
            FROM pg_auth_members m JOIN pg_roles mr ON mr.oid = m.member
            WHERE %1$s
            UNION
            SELECT db.datdba, dbo.oid
            FROM pg_database db JOIN pg_roles dbo ON dbo.rolname = 'pg_database_owner'
            WHERE db.datname = current_database()
        ),
        set_edges AS (
            SELECT DISTINCT m.member, m.roleid
            FROM pg_auth_members m
            WHERE %2$s
        ),
        chain AS (
            SELECT r.oid AS start_role, r.oid AS cur, ARRAY[r.oid] AS path
            FROM pg_roles r WHERE NOT r.rolsuper
            UNION ALL
            SELECT c.start_role, e.roleid, c.path || e.roleid
            FROM chain c JOIN edges e ON e.member = c.cur
            WHERE e.roleid <> ALL (c.path)
        ),
        set_chain AS (
            SELECT r.oid AS start_role, r.oid AS cur, ARRAY[r.oid] AS path
            FROM pg_roles r WHERE NOT r.rolsuper
            UNION ALL
            SELECT c.start_role, e.roleid, c.path || e.roleid
            FROM set_chain c JOIN set_edges e ON e.member = c.cur
            WHERE e.roleid <> ALL (c.path)
        ),
        -- Option B (#1291): azure_pg_admin's platform-implicit EXECUTE. sim_exec is EMPTY outside
        -- the tests-only simulation (%%11$s = false): vanilla PG cannot grant EXECUTE without an ACL
        -- entry or a membership, so the Testcontainers tests switch it on to model Azure, where
        -- azure_pg_admin and every role inheriting it pass has_function_privilege with neither.
        reach_az AS (
            SELECT DISTINCT ch.start_role AS role_oid
            FROM chain ch JOIN pg_roles a ON a.oid = ch.cur AND a.rolname = 'azure_pg_admin'
        ),
        sim_exec AS (
            SELECT role_oid FROM reach_az WHERE %11$s
        ),
        cand AS (
            SELECT d.oid, d.fn, d.proowner, r.oid AS role_oid, r.rolname
            FROM defs d CROSS JOIN pg_roles r
            WHERE NOT r.rolsuper
              AND r.oid <> d.proowner
              AND r.rolname <> 'arggon_app'
              AND (has_function_privilege(r.oid, d.oid, 'EXECUTE') OR r.oid IN (SELECT role_oid FROM sim_exec))
        ),
        hops AS (
            SELECT x.path, string_agg(quote_ident(pr.rolname), ' -> ' ORDER BY u.ord) AS txt
            FROM (SELECT DISTINCT path FROM chain UNION SELECT DISTINCT path FROM set_chain) x
            CROSS JOIN LATERAL unnest(x.path) WITH ORDINALITY AS u(roid, ord)
            JOIN pg_roles pr ON pr.oid = u.roid
            GROUP BY x.path
        ),
        paths AS (
            SELECT c.oid, c.role_oid,
                   CASE
                       WHEN cardinality(ch.path) = 1 THEN 'direct proacl entry'
                       ELSE 'membership ' || h.txt
                            || CASE WHEN ch.cur = c.proowner THEN ' (function owner)'
                                    ELSE format(' (proacl entry for %%I)', pg_get_userbyid(ch.cur)) END
                   END AS how, ch.path, 'inherit'::text AS kind,
                   (cardinality(ch.path) = 2 AND ch.cur <> c.proowner
                    AND pg_get_userbyid(ch.cur) = 'arggon_app'
                    AND %3$L <> '' AND c.rolname = %3$L) AS accepted
            FROM cand c
            JOIN chain ch ON ch.start_role = c.role_oid
            JOIN hops h ON h.path = ch.path
            WHERE ch.cur = c.proowner
               OR EXISTS (SELECT 1 FROM acl x WHERE x.oid = c.oid AND x.grantee = ch.cur)
        ),
        set_paths0 AS (
            -- SET ROLE <target>, then EXECUTE: the target can run it (or is a superuser).
            SELECT d.oid, d.fn, r.oid AS role_oid, r.rolname, sc.path,
                   'SET ROLE membership ' || h.txt
                   || CASE WHEN t.oid = d.proowner THEN ' (function owner)'
                           WHEN t.rolname = 'arggon_app' THEN ' (arggon_app can EXECUTE)'
                           WHEN t.rolsuper THEN ' (superuser)'
                           ELSE format(' (%%I can EXECUTE)', t.rolname) END AS how,
                   (cardinality(sc.path) = 2 AND t.rolname = 'arggon_app'
                    AND %3$L <> '' AND r.rolname = %3$L
                    AND EXISTS (SELECT 1 FROM edges e WHERE e.member = r.oid AND e.roleid = t.oid))
                   OR adm.ok AS accepted,
                   adm.ok AS admin_ok,
                   adm.api_blocked
            FROM defs d
            JOIN set_chain sc ON cardinality(sc.path) > 1
            JOIN pg_roles r ON r.oid = sc.start_role
            JOIN pg_roles t ON t.oid = sc.cur
            -- Owner-only admin exception (Security spec at d825113c), -v admin_set_role:
            --  (1) the FINAL target is the function owner, and the owner is not a superuser;
            --  (2) shape: admin -> owner, or admin -> <-v migrator> -> owner (the migrator's existing
            --      R-D2 / #1196 mint-owner edge). At most 3 roles; no other intermediate;
            --  (3) EVERY hop is SET-only (set_option=t, inherit_option=f; PG < 16 cannot express it,
            --      so nothing is accepted there), including the migrator -> owner hop;
            --  (4) no role on the path is a superuser, arggon_app, azure_pg_admin, the
            --      app_member_execute role, or "the api login". Before PR-B the script has no
            --      api-login variable, so "the api login" means any path role other than the owner
            --      and the admin that can EXECUTE some DEFINER it doesn't own WITHOUT SET ROLE
            --      (has_function_privilege): that is exactly the clone's api_exec=t shape.
            --  (5) -v api_login=<role> (%7$L): a path with that role on it is never accepted, and is
            --      reported on its own (api_blocked). The heuristic in (4) still applies.
            CROSS JOIN LATERAL (SELECT (
                   %4$L <> '' AND r.rolname = %4$L AND %4$L IS DISTINCT FROM %3$L
                   AND t.oid = d.proowner AND NOT t.rolsuper
                   AND (cardinality(sc.path) = 2
                        OR (cardinality(sc.path) = 3 AND %5$L <> '' AND pg_get_userbyid(sc.path[2]) = %5$L))
                   AND NOT EXISTS (
                       SELECT 1 FROM generate_subscripts(sc.path, 1) AS gi(i)
                       WHERE gi.i < cardinality(sc.path)
                         -- PG16 keeps one row per grantor: the hop is SET-only only if SOME row on
                         -- the pair has set_option=t and NO row has inherit_option=t.
                         AND NOT (EXISTS (SELECT 1 FROM pg_auth_members m
                                          WHERE m.member = sc.path[gi.i] AND m.roleid = sc.path[gi.i + 1] AND %6$s)
                                  AND NOT EXISTS (SELECT 1 FROM pg_auth_members m
                                                  WHERE m.member = sc.path[gi.i] AND m.roleid = sc.path[gi.i + 1] AND %8$s)))
                   AND NOT EXISTS (
                       SELECT 1 FROM unnest(sc.path) AS hp(roid) JOIN pg_roles hr ON hr.oid = hp.roid
                       WHERE hr.rolsuper
                          OR hr.rolname IN ('arggon_app', 'azure_pg_admin')
                          OR (%3$L <> '' AND hr.rolname = %3$L)
                          OR (hr.oid <> d.proowner AND hr.rolname <> %4$L
                              AND EXISTS (SELECT 1 FROM defs d2
                                          WHERE d2.proowner <> hr.oid
                                            AND has_function_privilege(hr.oid, d2.oid, 'EXECUTE'))))
                   ) AS base_ok,
                   (%7$L <> '' AND EXISTS (SELECT 1 FROM unnest(sc.path) AS ap2(roid)
                                           WHERE pg_get_userbyid(ap2.roid) = %7$L)) AS api_on) adm0
            CROSS JOIN LATERAL (SELECT adm0.base_ok AND NOT adm0.api_on AS ok,
                                       adm0.base_ok AND adm0.api_on AS api_blocked) adm
            JOIN hops h ON h.path = sc.path
            WHERE r.oid <> d.proowner
              AND r.rolname <> 'arggon_app'
              AND (t.rolsuper OR has_function_privilege(t.oid, d.oid, 'EXECUTE') OR t.oid IN (SELECT role_oid FROM sim_exec))
        ),
        set_paths AS (
            -- The migrator's own migrator -> owner hop is accepted ONLY as the tail of an accepted
            -- admin -> migrator -> owner path for the same function (the R-D2 / #1196 mint-owner
            -- edge, already checked SET-only there). On its own it still FAILs.
            SELECT s.oid, s.fn, s.role_oid, s.rolname, s.how, s.path, s.accepted OR s.mig_ok AS accepted, s.admin_ok, s.mig_ok, s.api_blocked
            FROM (SELECT s0.*,
                         EXISTS (SELECT 1 FROM set_paths0 a
                                 WHERE a.admin_ok AND a.oid = s0.oid AND cardinality(a.path) = 3
                                   AND a.path[2:3] = s0.path) AS mig_ok
                  FROM set_paths0 s0) s
        ),
        roles_fn AS (
            SELECT oid, fn, role_oid, rolname FROM cand
            UNION
            SELECT oid, fn, role_oid, rolname FROM set_paths
        ),
        all_paths AS (
            SELECT oid, role_oid, how, path, kind, accepted FROM paths
            UNION ALL
            SELECT oid, role_oid, how, path, 'set'::text, accepted FROM set_paths
        ),
        -- Option B (Gonzalo 2026-11-10 09:45 ART, #1291 comment 6767687564): EXACTLY three named,
        -- expiring lines, only on the 10 R-D2 helpers (signature-exact), only while %%9$L is true
        -- (c_dayc_expiry set and not passed, and M57 recorded). Each is role + path, never a wildcard:
        --   L3 azure_pg_admin: no ACL entry (nor PUBLIC) on the helper, no pg_auth_members edge to
        --      the owner or arggon_app, no path the check can resolve, and pg_has_role USAGE into
        --      BOTH the owner and arggon_app (platform-implicit; tests-only simulation: %%11$s);
        --   L1 c_optb_api_login / L2 c_optb_db_scripts_login (hard-coded): a direct INHERIT
        --      membership in azure_pg_admin, no ACL entry, L3 holding on that helper, and no path
        --      other than the SET ROLE twin of that same membership (role -> azure_pg_admin).
        -- Any other role (e.g. rehearsaladmin via azure_pg_admin), helper or path still FAILs.
        -- L4: the ONLY signature-exact copy of the 10 R-D2 helpers in this script (this branch is
        -- stacked on #1290, which lacks #1286). When dev is merged in after #1286 and #1290 merge,
        -- unify this list with #1286's v_rd2_helpers so the exception and R-D2 cannot drift.
        h10 AS (
            SELECT pg_catalog.to_regprocedure(x) AS oid
            FROM unnest(ARRAY['public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)',
                         'public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid)',
                         'public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone)',
                         'public.purge_state_transition(uuid,text,text,text,uuid)',
                         'public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)',
                         'public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text)',
                         'public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer)',
                         'public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer)',
                         'public.subscription_constancia_retention_audit()',
                         'public.subscription_constancia_release_legal_hold(uuid,text,uuid)']) AS x
        ),
        az AS (SELECT oid FROM pg_roles WHERE rolname = 'azure_pg_admin'),
        l3 AS (
            SELECT d.oid, d.fn, az.oid AS az_oid
            FROM defs d CROSS JOIN az
            WHERE %9$L::boolean
              AND d.oid IN (SELECT oid FROM h10 WHERE oid IS NOT NULL)
              AND (has_function_privilege(az.oid, d.oid, 'EXECUTE') OR az.oid IN (SELECT role_oid FROM sim_exec))
              AND NOT EXISTS (SELECT 1 FROM acl x WHERE x.oid = d.oid AND x.grantee IN (az.oid, 0))
              AND NOT EXISTS (SELECT 1 FROM pg_auth_members m
                              WHERE m.member = az.oid
                                AND m.roleid IN (d.proowner, (SELECT oid FROM pg_roles WHERE rolname = 'arggon_app')))
              AND NOT EXISTS (SELECT 1 FROM all_paths p WHERE p.oid = d.oid AND p.role_oid = az.oid)
              AND ((pg_has_role(az.oid, d.proowner, 'USAGE')
                    AND pg_has_role(az.oid, (SELECT oid FROM pg_roles WHERE rolname = 'arggon_app'), 'USAGE'))
                   OR %11$s)
        ),
        optb AS (
            SELECT l3.oid, l3.fn, l3.az_oid AS role_oid, 'L3'::text AS line, 'azure_pg_admin'::name AS rolname,
                   'platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app)'::text AS how
            FROM l3
            UNION ALL
            SELECT l3.oid, l3.fn, r.oid, CASE WHEN r.rolname = %12$L THEN 'L1' ELSE 'L2' END, r.rolname,
                   format('INHERIT membership %%I -> azure_pg_admin', r.rolname)
            -- H1: L1/L2 match ONLY the hard-coded c_optb_api_login / c_optb_db_scripts_login (%%12$L,
            -- %%13$L); a -v value never names the exemption (a mismatching -v FAILs, below).
            FROM l3 JOIN pg_roles r ON r.rolname IN (%12$L, %13$L)
            WHERE NOT r.rolsuper AND r.oid <> l3.az_oid
              AND EXISTS (SELECT 1 FROM edges e WHERE e.member = r.oid AND e.roleid = l3.az_oid)
              AND NOT EXISTS (SELECT 1 FROM acl x WHERE x.oid = l3.oid AND x.grantee = r.oid)
              AND NOT EXISTS (SELECT 1 FROM all_paths p
                              WHERE p.oid = l3.oid AND p.role_oid = r.oid
                                AND NOT (p.kind = 'set' AND p.path = ARRAY[r.oid, l3.az_oid]))
        ),
        verdict AS (
            SELECT f.fn, f.rolname,
                   string_agg(p.how, ' | ' ORDER BY p.how COLLATE "C") FILTER (WHERE NOT p.accepted) AS bad,
                   bool_or(p.accepted) AS any_accepted,
                   EXISTS (SELECT 1 FROM acl x WHERE x.oid = f.oid AND x.grantee = 0) AS via_public,
                   EXISTS (SELECT 1 FROM cand c WHERE c.oid = f.oid AND c.role_oid = f.role_oid) AS has_priv,
                   EXISTS (SELECT 1 FROM optb o WHERE o.oid = f.oid AND o.role_oid = f.role_oid) AS optb_ok
            FROM roles_fn f LEFT JOIN all_paths p ON p.oid = f.oid AND p.role_oid = f.role_oid
            GROUP BY f.oid, f.fn, f.role_oid, f.rolname
        )
        SELECT (SELECT coalesce(array_agg(msg ORDER BY msg COLLATE "C"), ARRAY[]::text[]) FROM (
            SELECT format('SECURITY DEFINER %%s is executable by %%I via %%s (only arggon_app and the owner may EXECUTE)',
                          v.fn, v.rolname, v.bad) AS msg
            FROM verdict v WHERE v.bad IS NOT NULL AND NOT v.optb_ok
            UNION ALL
            SELECT format('SECURITY DEFINER %%s is executable by %%I via an unresolved path (only arggon_app and the owner may EXECUTE)',
                          v.fn, v.rolname)
            FROM verdict v WHERE v.bad IS NULL AND v.has_priv AND NOT coalesce(v.any_accepted, false) AND NOT v.via_public AND NOT v.optb_ok
            UNION ALL
            SELECT format('SECURITY DEFINER %%s is executable by PUBLIC via PUBLIC proacl entry (only arggon_app and the owner may EXECUTE)', d.fn)
            FROM defs d WHERE EXISTS (SELECT 1 FROM acl x WHERE x.oid = d.oid AND x.grantee = 0)
        ) s),
               (SELECT coalesce(array_agg(m ORDER BY m COLLATE "C"), ARRAY[]::text[])
                FROM (SELECT DISTINCT format('%%s via %%s%%s', sp.fn, sp.how, CASE WHEN sp.mig_ok THEN ' [R-D2 migrator hop of the admin path]' ELSE '' END) AS m
                      FROM set_paths sp WHERE sp.admin_ok OR sp.mig_ok) am),
               (SELECT coalesce(array_agg(m ORDER BY m COLLATE "C"), ARRAY[]::text[])
                FROM (SELECT DISTINCT format('SECURITY DEFINER %%s: api login %%I (-v api_login, else c_optb_api_login) is on the admin SET ROLE path %%s; never accepted', sp.fn, %7$L, sp.how) AS m
                      FROM set_paths sp WHERE sp.api_blocked) ab),
               (SELECT coalesce(array_agg(m ORDER BY m COLLATE "C"), ARRAY[]::text[])
                FROM (SELECT format('option B %%s accepted: %%I on %%s via %%s', o.line, o.rolname, o.fn, o.how) AS m FROM optb o) ob),
               (SELECT coalesce(array_agg(o.oid::text || '|' || o.rolname || '|' || o.line), ARRAY[]::text[]) FROM optb o)
    $exec$, v_edge, v_set_edge, v_app_member, v_admin, migrator,
       CASE WHEN current_setting('server_version_num')::int >= 160000 THEN 'm.set_option' ELSE 'false' END,
       api,
       CASE WHEN current_setting('server_version_num')::int >= 160000 THEN 'm.inherit_option' ELSE 'true' END,
       v_optb, v_db_scripts, CASE WHEN v_sim THEN 'true' ELSE 'false' END,
       c_optb_api_login, c_optb_db_scripts_login)
        INTO v_exec_problems, v_admin_matched, v_api_blocked, v_optb_lines, v_optb_keys;
    IF pg_catalog.cardinality(v_exec_problems) > 0 THEN
        v_exec_problems := v_exec_problems || v_optb_problems;
    END IF;
    FOREACH v_optb_line IN ARRAY v_optb_lines LOOP
        RAISE NOTICE 'strict DEFINER EXECUTE: % (expires c_dayc_expiry %)', v_optb_line, v_expiry;
    END LOOP;
    IF api <> '' AND api <> c_optb_api_login THEN
        v_exec_problems := v_exec_problems || format('-v api_login=%I differs from c_optb_api_login=%I (option B L1 is hard-coded; change both in a Security-gated commit)', api, c_optb_api_login);
    END IF;
    IF v_db_scripts <> '' AND v_db_scripts <> c_optb_db_scripts_login THEN
        v_exec_problems := v_exec_problems || format('-v db_scripts_login=%I differs from c_optb_db_scripts_login=%I (option B L2 is hard-coded; change both in a Security-gated commit)', v_db_scripts, c_optb_db_scripts_login);
    END IF;
    IF api <> '' THEN
        IF v_admin <> '' AND v_admin = api THEN
            v_exec_problems := v_exec_problems || format('-v admin_set_role=%I equals -v api_login: the admin SET ROLE exception must never be the API login', v_admin);
        END IF;
        IF v_app_member <> '' AND v_app_member <> api THEN
            v_exec_problems := v_exec_problems || format('-v app_member_execute=%I differs from -v api_login=%I: PR-B names the API login as the only accepted app member', v_app_member, api);
        END IF;
        v_exec_problems := v_exec_problems || v_api_blocked;
        RAISE NOTICE 'strict DEFINER EXECUTE: api login % (-v api_login): never accepted as or on an admin SET ROLE path', quote_ident(api);
    END IF;
    IF v_admin <> '' THEN
        IF v_admin = v_app_member THEN
            v_exec_problems := v_exec_problems || format('-v admin_set_role=%I equals -v app_member_execute: the admin SET ROLE exception must never be the app/API login', v_admin);
        END IF;
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = v_admin AND rolsuper) THEN
            v_exec_problems := v_exec_problems || format('-v admin_set_role=%I is a superuser (a non-SET path: superusers bypass EXECUTE ACLs)', v_admin);
        END IF;
        v_exec_problems := v_exec_problems || ARRAY(
            SELECT q.msg FROM (SELECT CASE WHEN ap.proowner = ar.oid
                        THEN format('SECURITY DEFINER %s is owned by -v admin_set_role=%I (only the -v migrator''s R-D2 ownership is accepted)', ap.oid::regprocedure, v_admin)
                        ELSE format('SECURITY DEFINER %s is executable by -v admin_set_role=%I without SET ROLE (non-SET path: inherit membership, direct or PUBLIC grant, or a platform-implicit privilege); only SET ROLE paths are accepted for it', ap.oid::regprocedure, v_admin) END AS msg
            FROM pg_proc ap JOIN pg_roles ar ON ar.rolname = v_admin
            WHERE ap.pronamespace = 'public'::regnamespace AND ap.prosecdef AND NOT ar.rolsuper
              AND ((ap.proowner = ar.oid AND v_admin IS DISTINCT FROM migrator)
                   OR (ap.proowner <> ar.oid AND has_function_privilege(ar.oid, ap.oid, 'EXECUTE')))) q
            ORDER BY q.msg COLLATE "C");
        IF cardinality(v_admin_matched) > 0 THEN
            RAISE NOTICE 'strict DEFINER EXECUTE: admin SET ROLE exception % accepted % SET ROLE path(s) (owner-only, SET-only; -v admin_set_role): %', quote_ident(v_admin), cardinality(v_admin_matched), array_to_string(v_admin_matched, '; ');
        ELSE
            RAISE NOTICE 'strict DEFINER EXECUTE: -v admin_set_role=% matched no owner-only SET ROLE path; nothing accepted', quote_ident(v_admin);
        END IF;
    END IF;
    PERFORM pg_catalog.set_config('search_path', v_exec_search_path, true);
  FOREACH v_msg IN ARRAY v_exec_problems LOOP
     fails := fails || ('P07x '||v_msg);
     RAISE NOTICE 'FAIL P07x %', v_msg;
  END LOOP;
  IF cardinality(v_exec_problems) = 0 THEN
     RAISE NOTICE 'PASS P07x only arggon_app and the owner can EXECUTE the SECURITY DEFINER functions in public';
  END IF;
  -- P07 api EXECUTE, decided from P07x's option B result: ACCEPTED only when P07x accepted the
  -- same helper for the same role (-v api_login) on its option B path; otherwise FAIL as before.
  FOR v_i IN 1 .. coalesce(cardinality(v_p07_deferred), 0) LOOP
     SELECT split_part(k, '|', 3) INTO v_line FROM unnest(v_optb_keys) k
      WHERE split_part(k, '|', 1) = v_p07_deferred[v_i] AND split_part(k, '|', 2) = api LIMIT 1;
     IF v_optb AND v_line IS NOT NULL THEN
        RAISE NOTICE 'ACCEPTED P07 % (option B, line %, expires %)', v_p07_msgs[v_i], v_line, v_expiry;
     ELSE
        fails := fails || ('P07 '||v_p07_deferred[v_i]::oid::regprocedure::text);
        RAISE NOTICE 'FAIL P07 %', v_p07_msgs[v_i];
     END IF;
  END LOOP;

  -- P08 #1036 PaymentTransactions.StoreId contract (Day B)
  IF phase='dayB' THEN
     SELECT a.attnotnull INTO r FROM pg_attribute a WHERE a.attrelid='"PaymentTransactions"'::regclass AND a.attname='StoreId';
     EXECUTE 'SELECT count(*) FROM "PaymentTransactions" WHERE "StoreId" IS NULL' INTO n;
     IF NOT coalesce(r.attnotnull,false) OR n>0 THEN fails := fails || 'P08 StoreId'::text;
        RAISE NOTICE 'FAIL P08 PaymentTransactions.StoreId notnull=% nulls=%', r.attnotnull, n;
     ELSE RAISE NOTICE 'PASS P08 PaymentTransactions.StoreId NOT NULL, 0 nulls'; END IF;
     IF has_schema_privilege('public','public','CREATE') THEN fails := fails || 'P09 PUBLIC CREATE'::text;
        RAISE NOTICE 'FAIL P09 PUBLIC still has CREATE on schema public (M39 #1202)';
     ELSE RAISE NOTICE 'PASS P09 PUBLIC has no CREATE on schema public'; END IF;
     IF NOT has_schema_privilege(migrator,'public','CREATE') THEN fails := fails || 'P09 migrator CREATE'::text;
        RAISE NOTICE 'FAIL P09m migrator lost CREATE on public';
     ELSE RAISE NOTICE 'PASS P09m migrator keeps CREATE on public'; END IF;
  END IF;

  -- P10 M01 ownership result buckets and row counts (compare to precheck C13c / C19)
  EXECUTE 'SELECT count(*) FILTER (WHERE "OwnerType"=1) s, count(*) FILTER (WHERE "OwnerType"=2) p, count(*) t FROM "Products"' INTO r;
  RAISE NOTICE 'INFO P10 Products store-owned=% platform=% total=%', r.s, r.p, r.t;
  EXECUTE 'SELECT count(*) FILTER (WHERE "OwnerType"=1) s, count(*) FILTER (WHERE "OwnerType"=2) p, count(*) t FROM "Categories"' INTO r;
  RAISE NOTICE 'INFO P10 Categories store-owned=% platform=% total=%', r.s, r.p, r.t;
  FOR r IN SELECT unnest(ARRAY['StoreProducts','EcommerceOrderItems','PaymentTransactions','WebhookEvents','Stores']) t LOOP
     EXECUTE format('SELECT count(*) FROM public.%I', r.t) INTO n; RAISE NOTICE 'INFO P10c count %=%', r.t, n; END LOOP;

  IF cardinality(fails)>0 THEN RAISE EXCEPTION 'RELEASE POSTCHECK % FAILED: %', phase, array_to_string(fails,'; '); END IF;
  RAISE NOTICE 'RELEASE POSTCHECK % PASSED', phase;
END $rp$;
ROLLBACK;
