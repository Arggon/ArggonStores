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
  res text[] := '{}'; i int; fails text; v_cnt bigint; v_txt text; v_txt2 text; owner_sev text := 'INFO'; v_bool bool; schema_owner text; db_owner text;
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
         AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_proc'::regclass AND d.objid=p.oid AND d.deptype='e')
         -- skip ONLY range/multirange constructors: internal dependency on a pg_range rngtypid/rngmultitypid type,
         -- and never a SECURITY DEFINER function (constructors are always SECURITY INVOKER)
         AND (p.prosecdef OR NOT EXISTS (SELECT 1 FROM pg_depend d JOIN pg_range r ON d.refobjid IN (r.rngtypid, r.rngmultitypid)
                          WHERE d.classid='pg_proc'::regclass AND d.objid=p.oid AND d.refclassid='pg_type'::regclass AND d.deptype='i'));
    ELSIF i = 5 THEN
      SELECT count(*), string_agg(t.typname||'('||pg_get_userbyid(t.typowner)||')', ', ') INTO v_cnt, v_txt
        FROM pg_type t WHERE t.typnamespace='public'::regnamespace AND (t.typtype IN ('e','d','r') OR (t.typtype='c' AND (SELECT relkind FROM pg_class WHERE oid=t.typrelid)='c'))
         AND pg_get_userbyid(t.typowner) <> mig
         AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid='pg_type'::regclass AND d.objid=t.oid AND d.deptype='e');
    END IF;
    res := res || ARRAY[[ (ARRAY['D01 table owners','D02 sequence owners','D03 view owners','D04 function/procedure owners','D05 enum/domain/range/composite type owners'])[i],
      CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(left(v_txt,400), 'all owned by '||mig), '0 not owned by migrator']];
  END LOOP;

  -- D06 __EFMigrationsHistory owner explicitly (the bundle writes it)
  SELECT pg_get_userbyid(relowner) INTO v_txt FROM pg_class WHERE oid = to_regclass('public."__EFMigrationsHistory"');
  res := res || ARRAY[['D06 __EFMigrationsHistory owner', CASE WHEN v_txt=mig THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'missing'), mig]];

  -- D07 public schema privileges. The migrator needs USAGE+CREATE on public, not ownership (Architect: keep
  -- ALTER SCHEMA public OWNER out). FAIL if the migrator lacks it, or PUBLIC / arggon_app have CREATE.
  -- The api login's own CREATE is shown here but gated by D13/strict mode (it's an admin until PR-B).
  SELECT pg_get_userbyid(nspowner) INTO schema_owner FROM pg_namespace WHERE nspname='public';
  SELECT pg_get_userbyid(datdba) INTO db_owner FROM pg_database WHERE datname=current_database();
  v_bool := has_schema_privilege(mig,'public','USAGE') AND has_schema_privilege(mig,'public','CREATE')
        AND NOT EXISTS (SELECT 1 FROM pg_namespace n, aclexplode(coalesce(n.nspacl, acldefault('n', n.nspowner))) a
                         WHERE n.nspname='public' AND a.grantee=0 AND a.privilege_type='CREATE')
        AND NOT coalesce((SELECT has_schema_privilege(r.oid,'public','CREATE') FROM pg_roles r WHERE r.rolname='arggon_app'), false);
  res := res || ARRAY[['D07 public schema: migrator USAGE+CREATE; PUBLIC and arggon_app no CREATE',
    CASE WHEN v_bool THEN 'PASS' ELSE 'FAIL' END,
    'owner '||schema_owner||', db owner '||db_owner||', migrator CREATE='||has_schema_privilege(mig,'public','CREATE')
      ||', api CREATE='||coalesce((SELECT has_schema_privilege(r.oid,'public','CREATE')::text FROM pg_roles r WHERE r.rolname=api),'n/a'),
    'migrator CREATE=true; no CREATE for PUBLIC/arggon_app']];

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
    -- D11: any object in public owned by the api login or a role it is a MEMBER of: always FAIL.
    SELECT count(*), string_agg(DISTINCT owner, ', ') INTO v_cnt, v_txt FROM (
      SELECT pg_get_userbyid(relowner) owner FROM pg_class WHERE relnamespace='public'::regnamespace
      UNION ALL SELECT pg_get_userbyid(proowner) FROM pg_proc WHERE pronamespace='public'::regnamespace
      UNION ALL SELECT pg_get_userbyid(typowner) FROM pg_type WHERE typnamespace='public'::regnamespace) o
     WHERE pg_has_role(api, owner, 'MEMBER');
    res := res || ARRAY[['D11 api login owns no object in public (incl. via any membership)', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END,
      coalesce('inherits/owns via: '||v_txt, 'none'), '0']];
    -- D11b: owners of schema public and of the database. On Azure Flexible Server these are typically
    -- azure_pg_admin, which the old api login is a member of until PR-B: ownership reached ONLY through
    -- azure_pg_admin is INFO here (FAIL in strict mode, #949). Reached any other way (directly, another
    -- role, superuser): FAIL.
    WITH RECURSIVE reach(r) AS (
        SELECT oid FROM pg_roles WHERE rolname=api
        UNION SELECT am.roleid FROM pg_auth_members am JOIN reach ON am.member=reach.r
         WHERE am.roleid IS DISTINCT FROM (SELECT oid FROM pg_roles WHERE rolname='azure_pg_admin')),
      o(what, owner) AS (
        SELECT 'schema public', nspowner FROM pg_namespace WHERE nspname='public'
        UNION ALL SELECT 'database', datdba FROM pg_database WHERE datname=current_database())
    SELECT string_agg(o.what||'='||pg_get_userbyid(o.owner), ', ') FILTER (WHERE o.owner IN (SELECT r FROM reach) OR (SELECT rolsuper FROM pg_roles WHERE rolname=api)),
           string_agg(o.what||'='||pg_get_userbyid(o.owner), ', ') FILTER (WHERE NOT (o.owner IN (SELECT r FROM reach) OR (SELECT rolsuper FROM pg_roles WHERE rolname=api)) AND pg_has_role(api, o.owner, 'MEMBER'))
      INTO v_txt, v_txt2 FROM o WHERE pg_get_userbyid(o.owner) <> 'pg_database_owner';
    res := res || ARRAY[['D11b api login does not own schema public or the database (incl. via membership)',
      CASE WHEN v_txt IS NOT NULL THEN 'FAIL' WHEN v_txt2 IS NOT NULL THEN owner_sev ELSE 'PASS' END,
      concat_ws('; ', 'owns: '||v_txt, 'only via azure_pg_admin: '||v_txt2, CASE WHEN v_txt IS NULL AND v_txt2 IS NULL THEN 'none' END),
      'none (only-via-azure_pg_admin is INFO before PR-B, FAIL with strict)']];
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
