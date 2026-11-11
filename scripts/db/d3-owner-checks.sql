-- D3 (AddAppDbRole, #910) owner pre-checks (ArggonStores Data). READ-ONLY, writes nothing.
-- Run as an Entra admin against database "stores", BEFORE the D3 deploy:
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores \
--        -v api_login=api_identity-zte5gyclyjcfe -f d3-owner-checks.sql
-- Each check prints 'Dnn <check> | PASS/FAIL/INFO | detail | expected: ...'. Any FAIL raises an
-- exception at the end, so psql exits 3 (gate: fail on non-zero). Extension-owned objects are skipped.
-- Optional: -v strict=1 after PR-B (#945) turns D11b, D13 and S01-S06 (API login least privilege, #949)
-- from INFO into FAIL (strict accepts 0/1/true/false/on/off, else exit 3; the header prints "strict 0/1").
-- -v secdef_allow='public.f(integer, text),g()' allowlists extra SECURITY DEFINER functions for S04.
-- Built-in allowlist always includes #1003b-auth mint and #1143 export mark:
--   purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid)
--   purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid),purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone),purge_state_transition(uuid,text,text,text,uuid),subscription_constancia_release_legal_hold(uuid,text,uuid),subscription_constancia_retention_audit()
-- Pass -v secdef_allow=... to add more; both entries are merged in either way.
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
\if :{?strict}
\else
\set strict 0
\endif
-- strict accepts only 0/1/true/false/on/off (any case); anything else, including empty, is an error (exit 3).
SELECT lower(:'strict') IN ('0','1','true','false','on','off') AS d3_strict_ok,
       lower(:'strict') IN ('1','true','on') AS d3_strict_on \gset
\if :d3_strict_ok
\else
\echo 'invalid -v strict (use 0/1/true/false/on/off):' :'strict'
DO $$BEGIN RAISE EXCEPTION 'invalid -v strict'; END$$;
\endif
\if :d3_strict_on
\set strict_n 1
\else
\set strict_n 0
\endif
\echo 'd3-owner-checks: strict' :strict_n
\if :{?secdef_allow}
\else
\set secdef_allow 'purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid),purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid),purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone),purge_state_transition(uuid,text,text,text,uuid),subscription_constancia_release_legal_hold(uuid,text,uuid),subscription_constancia_retention_audit()'
\endif
BEGIN READ ONLY;
SET LOCAL statement_timeout = '60s';
SET LOCAL lock_timeout = '2s';
SELECT set_config('d3.migrator', :'migrator', true), set_config('d3.api', :'api_login', true),
       set_config('d3.strict', :'strict_n', true),
       set_config('d3.secdef_allow', :'secdef_allow', true);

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
  res text[] := '{}'; i int; fails text; v_cnt bigint; v_txt text; v_txt2 text; v_bool bool; schema_owner text; db_owner text;
  is_strict bool := current_setting('d3.strict') = '1';
  sev text := CASE WHEN current_setting('d3.strict') = '1' THEN 'FAIL' ELSE 'INFO' END;
  owner_sev text := sev; -- D11b: ownership only via azure_pg_admin (INFO before PR-B, FAIL in strict)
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
    -- D13 and S01..S06: the API login's least-privilege surface (#949, gate for #945 / PR-B).
    -- Default mode: violations are INFO (the API is still an Entra admin before PR-B).
    -- -v strict=1 (post-PR-B): every violation is FAIL.
    SELECT rolsuper INTO v_bool FROM pg_roles WHERE rolname=api;
    v_bool := v_bool OR coalesce((SELECT pg_has_role(api, r.oid, 'MEMBER') FROM pg_roles r WHERE r.rolname='azure_pg_admin'), false);
    res := res || ARRAY[['D13 api login not superuser/azure_pg_admin', CASE WHEN v_bool THEN sev ELSE 'PASS' END,
      'superuser or azure_pg_admin member='||v_bool, 'false (INFO before PR-B; FAIL with -v strict=1)']];

    SELECT count(*), string_agg(r.rolname, ', ' ORDER BY r.rolname) INTO v_cnt, v_txt FROM pg_roles r
     WHERE r.rolname LIKE 'pg\_%' AND r.rolname <> 'pg_database_owner' AND pg_has_role(api, r.oid, 'MEMBER');
    res := res || ARRAY[['S01 api login in no pg_* predefined role', CASE WHEN v_cnt=0 THEN 'PASS' ELSE sev END, coalesce(v_txt,'none'), 'none (MEMBER, recursive)']];

    -- the login itself and every role it can SET ROLE to (MEMBER, recursive)
    SELECT coalesce(string_agg(r.rolname||': '||concat_ws('/', CASE WHEN r.rolsuper AND r.rolname<>api THEN 'SUPERUSER' END,
                     CASE WHEN r.rolcreaterole THEN 'CREATEROLE' END, CASE WHEN r.rolcreatedb THEN 'CREATEDB' END,
                     CASE WHEN r.rolbypassrls THEN 'BYPASSRLS' END, CASE WHEN r.rolreplication THEN 'REPLICATION' END), ', ' ORDER BY r.rolname), '')
      INTO v_txt FROM pg_roles r
     WHERE (r.rolname=api OR pg_has_role(api, r.oid, 'MEMBER'))
       AND ((r.rolsuper AND r.rolname<>api) OR r.rolcreaterole OR r.rolcreatedb OR r.rolbypassrls OR r.rolreplication);
    res := res || ARRAY[['S02 api login (and roles it can SET ROLE to) has no CREATEROLE/CREATEDB/BYPASSRLS/REPLICATION/SUPERUSER', CASE WHEN v_txt='' THEN 'PASS' ELSE sev END, coalesce(nullif(v_txt,''),'none'), 'none']];

    v_txt := concat_ws(', ',
      CASE WHEN has_database_privilege(api, current_database(), 'CREATE') THEN 'CREATE on database' END,
      CASE WHEN has_database_privilege(api, current_database(), 'TEMP') THEN 'TEMP on database' END,
      (SELECT string_agg('CREATE on schema '||quote_ident(n.nspname), ', ' ORDER BY n.nspname) FROM pg_namespace n
        WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\_%'
          AND has_schema_privilege(api, n.oid, 'CREATE')));
    res := res || ARRAY[['S03 api login has no CREATE on the database or any schema, no TEMP on the database', CASE WHEN v_txt='' THEN 'PASS' ELSE sev END, coalesce(nullif(v_txt,''),'none'), 'none']];

    -- includes functions that belong to extensions. Allowlist matching: whitespace ignored, 'public.' optional,
    -- commas inside (...) kept, the same as d3-ownership-transfer.sql.
    SELECT count(*), string_agg(f.sig, ', ') INTO v_cnt, v_txt FROM (
      SELECT regexp_replace(regexp_replace(p.pronamespace::regnamespace::text||'.'||p.proname||'('||oidvectortypes(p.proargtypes)||')',
                            '[[:space:]]+', '', 'g'), '^public[.]', '') AS sig
        FROM pg_proc p
       WHERE p.pronamespace NOT IN ('pg_catalog'::regnamespace, 'information_schema'::regnamespace)
         AND p.prosecdef AND has_function_privilege(api, p.oid, 'EXECUTE')) f
     WHERE NOT (f.sig = ANY (coalesce(array(
              SELECT regexp_replace(a, '^public[.]', '')
                FROM unnest(
                  regexp_split_to_array(
                    nullif(regexp_replace(
                      current_setting('d3.secdef_allow')
                        || ',purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid),purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid),purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone),purge_state_transition(uuid,text,text,text,uuid),subscription_constancia_release_legal_hold(uuid,text,uuid),subscription_constancia_retention_audit()',
                      '[[:space:]]+', '', 'g'), ''),
                    ',(?![^()]*[)])')) a), '{}')));
    res := res || ARRAY[['S04 api login can execute no SECURITY DEFINER function (outside -v secdef_allow)', CASE WHEN v_cnt=0 THEN 'PASS' ELSE sev END, coalesce(left(v_txt,400),'none'), 'none']];

    SELECT count(*), string_agg(DISTINCT owner, ', ') INTO v_cnt, v_txt FROM (
      SELECT pg_get_userbyid(c.relowner) owner FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
       WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\_toast%' AND n.nspname NOT LIKE 'pg\_temp%'
      UNION ALL SELECT pg_get_userbyid(p.proowner) FROM pg_proc p WHERE p.pronamespace NOT IN ('pg_catalog'::regnamespace, 'information_schema'::regnamespace)
      UNION ALL SELECT pg_get_userbyid(t.typowner) FROM pg_type t JOIN pg_namespace n ON n.oid=t.typnamespace
       WHERE n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg\_toast%' AND n.nspname NOT LIKE 'pg\_temp%'
      UNION ALL SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname NOT IN ('pg_catalog','information_schema') AND nspname NOT LIKE 'pg\_%'
      UNION ALL SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname=current_database()) o
     WHERE owner <> 'pg_database_owner' AND pg_has_role(api, owner, 'MEMBER');
    res := res || ARRAY[['S05 api login owns no object in any schema nor the database (incl. via membership)', CASE WHEN v_cnt=0 THEN 'PASS' ELSE sev END, coalesce('owns via: '||v_txt,'none'), 'none']];

    SELECT count(*), string_agg(DISTINCT pg_get_userbyid(a.defaclrole)||':'||a.defaclobjtype::text, ', ') INTO v_cnt, v_txt
      FROM pg_default_acl a, aclexplode(a.defaclacl) x
     WHERE a.defaclrole = (SELECT oid FROM pg_roles WHERE rolname=mig) AND x.grantee = 0;
    res := res || ARRAY[['S06 migrator default privileges grant nothing to PUBLIC', CASE WHEN v_cnt=0 THEN 'PASS' ELSE sev END, coalesce(v_txt,'none'), 'none']];
  END IF;

  FOR i IN 1..coalesce(array_length(res,1),0) LOOP
    RAISE NOTICE '% | % | % | expected: %', res[i][1], res[i][2], res[i][3], res[i][4];
    IF res[i][2]='FAIL' THEN fails := coalesce(fails||', ','')||res[i][1]; END IF;
  END LOOP;
  IF fails IS NOT NULL THEN RAISE EXCEPTION 'D3 owner checks: FAIL (%)', fails; END IF;
  RAISE NOTICE 'D3 owner checks: ALL PASS (migrator %, strict %)', mig, current_setting('d3.strict');
END $$;
ROLLBACK;
