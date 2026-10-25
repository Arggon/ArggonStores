-- D3 (AddAppDbRole, #910) owner pre-checks (ArggonStores Data). READ-ONLY, writes nothing.
-- Run as an Entra admin against database "stores", BEFORE the D3 deploy:
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores \
--        -v api_login=api_identity-zte5gyclyjcfe -f d3-owner-checks.sql
-- Each check prints 'Dnn <check> | PASS/FAIL/INFO | detail | expected: ...'. Any FAIL raises an
-- exception at the end, so psql exits 3 (gate: fail on non-zero). Extension-owned objects are skipped.
\set ON_ERROR_STOP on
\if :{?migrator}
\else
\echo 'set -v migrator=<role that runs the EF bundle>'
DO $$BEGIN RAISE EXCEPTION 'missing -v migrator'; END$$;
\endif
\if :{?api_login}
\else
\echo 'set -v api_login=<role the API connects as>'
DO $$BEGIN RAISE EXCEPTION 'missing -v api_login'; END$$;
\endif
BEGIN READ ONLY;
SET LOCAL statement_timeout = '60s';
SET LOCAL lock_timeout = '2s';
SELECT set_config('d3.migrator', :'migrator', true), set_config('d3.api', :'api_login', true);

-- Detail listing (only non-migrator owners; expected: 0 rows)
SELECT k AS kind, obj, owner FROM (
  SELECT CASE c.relkind WHEN 'r' THEN 'table' WHEN 'p' THEN 'table' WHEN 'S' THEN 'sequence' WHEN 'v' THEN 'view' WHEN 'm' THEN 'matview' END k,
         c.relname::text obj, pg_get_userbyid(c.relowner)::text owner
    FROM pg_class c WHERE c.relnamespace='public'::regnamespace AND c.relkind IN ('r','p','S','v','m')
     AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_class'::regclass AND d.objid=c.oid AND d.deptype='e')
  UNION ALL
  SELECT CASE p.prokind WHEN 'p' THEN 'procedure' ELSE 'function' END, p.oid::regprocedure::text, pg_get_userbyid(p.proowner)::text
    FROM pg_proc p WHERE p.pronamespace='public'::regnamespace
     AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_proc'::regclass AND d.objid=p.oid AND d.deptype='e')
  UNION ALL
  SELECT 'type', t.typname::text, pg_get_userbyid(t.typowner)::text FROM pg_type t
   WHERE t.typnamespace='public'::regnamespace AND t.typtype IN ('e','d','c') AND (t.typtype<>'c' OR EXISTS (SELECT 1 FROM pg_class c WHERE c.oid=t.typrelid AND c.relkind='c'))
     AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_type'::regclass AND d.objid=t.oid AND d.deptype='e')
) x WHERE owner <> current_setting('d3.migrator') ORDER BY 1,2;

DO $$
DECLARE
  mig text := current_setting('d3.migrator'); api text := current_setting('d3.api');
  res text[] := '{}'; i int; fails text; v_cnt bigint; v_txt text; v_bool bool; schema_owner text; db_owner text;
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname=mig) THEN
    RAISE EXCEPTION 'migrator role % does not exist', mig;
  END IF;

  -- D01..D05 owners in public
  FOR i IN 1..5 LOOP
    SELECT count(*), string_agg(c.relname||'('||pg_get_userbyid(c.relowner)||')', ', ' ORDER BY c.relname)
      INTO v_cnt, v_txt FROM pg_class c
     WHERE c.relnamespace='public'::regnamespace
       AND c.relkind = ANY (CASE i WHEN 1 THEN ARRAY['r','p']::"char"[] WHEN 2 THEN ARRAY['S']::"char"[] WHEN 3 THEN ARRAY['v','m']::"char"[] ELSE ARRAY[]::"char"[] END)
       AND pg_get_userbyid(c.relowner) <> mig
       AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_class'::regclass AND d.objid=c.oid AND d.deptype='e');
    IF i = 4 THEN
      SELECT count(*), string_agg(p.oid::regprocedure||'('||pg_get_userbyid(p.proowner)||')', ', ') INTO v_cnt, v_txt
        FROM pg_proc p WHERE p.pronamespace='public'::regnamespace AND pg_get_userbyid(p.proowner) <> mig
         AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_proc'::regclass AND d.objid=p.oid AND d.deptype='e');
    ELSIF i = 5 THEN
      SELECT count(*), string_agg(t.typname||'('||pg_get_userbyid(t.typowner)||')', ', ') INTO v_cnt, v_txt
        FROM pg_type t WHERE t.typnamespace='public'::regnamespace AND t.typtype IN ('e','d') AND pg_get_userbyid(t.typowner) <> mig
         AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_type'::regclass AND d.objid=t.oid AND d.deptype='e');
    END IF;
    res := res || ARRAY[[ (ARRAY['D01 table owners','D02 sequence owners','D03 view owners','D04 function/procedure owners','D05 enum/domain owners'])[i],
      CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(left(v_txt,400), 'all owned by '||mig), '0 not owned by migrator']];
  END LOOP;

  -- D06 __EFMigrationsHistory owner explicitly (the bundle writes it)
  SELECT pg_get_userbyid(relowner) INTO v_txt FROM pg_class WHERE oid = to_regclass('public."__EFMigrationsHistory"');
  res := res || ARRAY[['D06 __EFMigrationsHistory owner', CASE WHEN v_txt=mig THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'missing'), mig]];

  -- D07 schema public owner. PG15+ default owner is pg_database_owner: accepted only if the migrator owns the DB.
  SELECT pg_get_userbyid(nspowner) INTO schema_owner FROM pg_namespace WHERE nspname='public';
  SELECT pg_get_userbyid(datdba) INTO db_owner FROM pg_database WHERE datname=current_database();
  res := res || ARRAY[['D07 schema public owner',
    CASE WHEN schema_owner=mig OR (schema_owner='pg_database_owner' AND db_owner=mig) THEN 'PASS' ELSE 'FAIL' END,
    schema_owner||' (database owner: '||db_owner||')', mig||', or pg_database_owner with the DB owned by '||mig]];

  -- D08 migrator can CREATE ROLE arggon_app, or it already exists
  SELECT rolcreaterole OR rolsuper INTO v_bool FROM pg_roles WHERE rolname=mig;
  SELECT count(*) INTO v_cnt FROM pg_roles WHERE rolname='arggon_app';
  res := res || ARRAY[['D08 migrator CREATEROLE or arggon_app exists', CASE WHEN v_bool OR v_cnt=1 THEN 'PASS' ELSE 'FAIL' END,
    'createrole='||v_bool||', arggon_app exists='||(v_cnt=1), 'either true']];

  -- D09 migrator has CREATE on schema public (needed for later migrations; GRANT needs ownership anyway)
  res := res || ARRAY[['D09 migrator CREATE on public', CASE WHEN has_schema_privilege(mig,'public','CREATE') THEN 'PASS' ELSE 'FAIL' END,
    has_schema_privilege(mig,'public','CREATE')::text, 'true']];

  -- D10..D12 API login is not the owner (directly or through membership) and not the migrator
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname=api) THEN
    res := res || ARRAY[['D10 api login exists', 'FAIL', api||' not found', 'the API role name as it appears in pg_roles']];
  ELSE
    res := res || ARRAY[['D10 api login is not the migrator', CASE WHEN api<>mig THEN 'PASS' ELSE 'FAIL' END, api, '<> '||mig]];
    SELECT count(*), string_agg(DISTINCT owner, ', ') INTO v_cnt, v_txt FROM (
      SELECT pg_get_userbyid(relowner) owner FROM pg_class WHERE relnamespace='public'::regnamespace
      UNION ALL SELECT pg_get_userbyid(proowner) FROM pg_proc WHERE pronamespace='public'::regnamespace
      UNION ALL SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname='public'
      -- the database owner effectively owns schema public (pg_database_owner), so it counts too
      UNION ALL SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname=current_database()) o
     WHERE owner <> 'pg_database_owner' AND pg_has_role(api, owner, 'MEMBER');
    res := res || ARRAY[['D11 api login owns nothing in public nor the database (incl. via any membership)', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END,
      coalesce('inherits/owns via: '||v_txt, 'none'), '0']];
    SELECT pg_has_role(api, mig, 'MEMBER') INTO v_bool;
    res := res || ARRAY[['D12 api login not a member of the migrator', CASE WHEN NOT v_bool THEN 'PASS' ELSE 'FAIL' END, v_bool::text, 'false']];
    SELECT rolsuper INTO v_bool FROM pg_roles WHERE rolname=api;
    res := res || ARRAY[['D13 api login superuser/admin (INFO before PR-B)', CASE WHEN v_bool OR coalesce((SELECT pg_has_role(api, r.oid, 'MEMBER') FROM pg_roles r WHERE r.rolname='azure_pg_admin'), false) THEN 'INFO' ELSE 'PASS' END,
      'superuser='||v_bool, 'expected INFO today (API is Entra admin); must be PASS before the connection switch']];
  END IF;

  FOR i IN 1..coalesce(array_length(res,1),0) LOOP
    RAISE NOTICE '% | % | % | expected: %', res[i][1], res[i][2], res[i][3], res[i][4];
    IF res[i][2]='FAIL' THEN fails := coalesce(fails||', ','')||res[i][1]; END IF;
  END LOOP;
  IF fails IS NOT NULL THEN RAISE EXCEPTION 'D3 owner checks: FAIL (%)', fails; END IF;
  RAISE NOTICE 'D3 owner checks: ALL PASS (migrator %)', mig;
END $$;
ROLLBACK;
