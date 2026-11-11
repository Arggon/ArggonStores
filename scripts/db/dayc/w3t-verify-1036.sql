-- w3t-verify-1036.sql: READ-ONLY Day C verify between W3T and W4 (RELEASE-PLAN L321, #1036).
-- Draft for PR-2 (scripts/db/dayc/w3t-verify-1036.sql); every byte is a Security gate.
-- Names re-checked against src/api/ArggonStores.Infrastructure/Migrations/
--   20261103180000_AddPaymentTransactionStoreIdFillTrigger1036.cs @63a181c2 (L41-42, L52, L56-60, L135-139).
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v migrator=github-actions-arggonstores -f w3t-verify-1036.sql
-- W05-W10 mirror sql/release-prechecks.sql (kit 362fdab6) C04 L66-83, C05 L85-97 (attributes only; arggon_app must
--   exist after Day A), C06 L104-115, C10 L141-144, C20 L230-234, C11 L146-150.
-- W03 body: md5 of prosrc with CR removed = md5 of the $fn$ body in the .cs (L61-86; repo checkout is
--   eol=crlf, so the applied body may carry CRLF: raw md5 is reported and must be one of the two known forms).
-- Any FAIL raises, so psql exits 3. Prints 'W3T VERIFY PASSED' on success. Writes nothing.
\set ON_ERROR_STOP 1
\if :{?migrator}
\else
  \set migrator 'github-actions-arggonstores'
\endif
/* pin the session search_path BEFORE BEGIN; every pre-BEGIN call is pg_catalog-qualified */ SELECT pg_catalog.set_config('search_path', 'pg_catalog, public, pg_temp', false) AS sp, pg_catalog.set_config('w3t.migrator', :'migrator', false) AS m \gset w3t_
BEGIN READ ONLY;
SET LOCAL statement_timeout = '60s';
SET LOCAL lock_timeout = '2s';
SET LOCAL search_path = pg_catalog, public, pg_temp;
SHOW search_path;
DO $w3t$
DECLARE
  fails text[] := '{}';
  c_head CONSTANT text := '20261103180000_AddPaymentTransactionStoreIdFillTrigger1036';
  c_trg  CONSTANT name := 'trg_payment_transactions_fill_store_id_1036';
  c_fn   CONSTANT name := 'payment_transactions_fill_store_id_1036';
  c_body_md5_lf   CONSTANT text := 'fc04e2883ad2b37b6723cfa91a2ee77d';  -- .cs $fn$ body, LF (906 bytes)
  c_body_md5_crlf CONSTANT text := '0ddf983da9e77b987039e03ca5111c80';  -- same body, CRLF (934 bytes; kit W3T script form)
  n bigint;
  mig text := pg_catalog.current_setting('w3t.migrator');
  v_tbl regclass; v_fn regprocedure; v_head text; v_rows bigint; r record;
BEGIN
  RAISE NOTICE 'INFO W00 user=% now_utc=%', current_user, pg_catalog.to_char(pg_catalog.now() AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS"Z"');
  -- W01 history head
  IF pg_catalog.to_regclass('public."__EFMigrationsHistory"') IS NULL THEN
    fails := fails || 'W01 no history'::text; RAISE NOTICE 'FAIL W01 __EFMigrationsHistory missing';
  ELSE
    EXECUTE 'SELECT max("MigrationId"), count(*) FROM public."__EFMigrationsHistory"' INTO v_head, v_rows;
    IF v_head IS DISTINCT FROM c_head THEN fails := fails || 'W01 head'::text;
      RAISE NOTICE 'FAIL W01 head=% rows=% expected=%', v_head, v_rows, c_head;
    ELSE RAISE NOTICE 'PASS W01 head=% rows=%', v_head, v_rows; END IF;
  END IF;
  v_tbl := pg_catalog.to_regclass('public."PaymentTransactions"');
  IF v_tbl IS NULL THEN
    fails := fails || 'W02 table'::text; RAISE NOTICE 'FAIL W02 public."PaymentTransactions" missing';
  ELSE
    -- W02 trigger: present, enabled 'O', not internal, BEFORE INSERT OR UPDATE FOR EACH ROW (tgtype 23), calls the function
    SELECT t.tgenabled, t.tgisinternal, t.tgtype, t.tgfoid, (t.tgqual IS NULL) AS noqual,
           pg_catalog.cardinality(t.tgattr::int2[]) AS ncols,
           (t.tgfoid = pg_catalog.to_regprocedure('public.payment_transactions_fill_store_id_1036()')) AS fn_ok INTO r
      FROM pg_catalog.pg_trigger t WHERE t.tgrelid = v_tbl AND t.tgname = c_trg;
    IF NOT FOUND THEN fails := fails || 'W02 trigger'::text; RAISE NOTICE 'FAIL W02 trigger % absent', c_trg;
    ELSIF r.tgenabled <> 'O' OR r.tgisinternal OR r.tgtype <> 23 OR NOT coalesce(r.fn_ok, false) OR NOT r.noqual OR r.ncols <> 0 THEN
      fails := fails || 'W02 trigger state'::text;
      RAISE NOTICE 'FAIL W02 trigger % tgenabled=% internal=% tgtype=% fn_ok=% no_when=% columns=%', c_trg, r.tgenabled, r.tgisinternal, r.tgtype, coalesce(r.fn_ok, false), r.noqual, r.ncols;
    ELSE RAISE NOTICE 'PASS W02 trigger % on public."PaymentTransactions" tgenabled=O tgtype=23 no WHEN, no column list, fn=public.%()', c_trg, c_fn; END IF;
    -- W04 "StoreId" present, uuid, NULLable
    SELECT a.attnotnull, pg_catalog.format_type(a.atttypid, a.atttypmod) AS typ INTO r
      FROM pg_catalog.pg_attribute a WHERE a.attrelid = v_tbl AND a.attname = 'StoreId' AND a.attnum > 0 AND NOT a.attisdropped;
    IF NOT FOUND THEN fails := fails || 'W04 column'::text; RAISE NOTICE 'FAIL W04 PaymentTransactions."StoreId" absent';
    ELSIF r.attnotnull OR r.typ <> 'uuid' THEN fails := fails || 'W04 column state'::text;
      RAISE NOTICE 'FAIL W04 PaymentTransactions."StoreId" type=% notnull=%', r.typ, r.attnotnull;
    ELSE RAISE NOTICE 'PASS W04 PaymentTransactions."StoreId" present, uuid, NULLable'; END IF;
  END IF;
  -- W03 function: present, returns trigger, plpgsql, SECURITY INVOKER, pinned search_path, owned by the migrator
  v_fn := pg_catalog.to_regprocedure('public.payment_transactions_fill_store_id_1036()');
  IF v_fn IS NULL THEN fails := fails || 'W03 function'::text; RAISE NOTICE 'FAIL W03 function public.%() absent', c_fn;
  ELSE
    SELECT p.prosecdef, p.prorettype::regtype::text AS rt, l.lanname, pg_catalog.array_to_string(p.proconfig, ',') AS cfg,
           pg_catalog.pg_get_userbyid(p.proowner)::text AS owner,
           pg_catalog.md5(pg_catalog.replace(p.prosrc, E'\r', '')) AS body_lf, pg_catalog.md5(p.prosrc) AS body_raw INTO r
      FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_language l ON l.oid = p.prolang WHERE p.oid = v_fn;
    IF r.prosecdef OR r.rt <> 'trigger' OR r.lanname <> 'plpgsql'
       OR r.cfg IS DISTINCT FROM 'search_path=pg_catalog, public, pg_temp' OR r.owner <> mig
       OR r.body_lf <> c_body_md5_lf OR r.body_raw NOT IN (c_body_md5_lf, c_body_md5_crlf) THEN
      fails := fails || 'W03 function state'::text;
      RAISE NOTICE 'FAIL W03 function public.%() secdef=% returns=% lang=% config=% owner=% body_md5_lf=% body_md5_raw=%', c_fn, r.prosecdef, r.rt, r.lanname, r.cfg, r.owner, r.body_lf, r.body_raw;
    ELSE RAISE NOTICE 'PASS W03 function public.%() SECURITY INVOKER, returns trigger, plpgsql, search_path pinned, owner=migrator, body md5 %', c_fn, c_body_md5_lf;
      RAISE NOTICE 'INFO W03b body raw md5=% (% form)', r.body_raw, CASE WHEN r.body_raw = c_body_md5_crlf THEN 'CRLF' ELSE 'LF' END; END IF;
  END IF;
  -- W05 = C04 (release-prechecks.sql L66-83): every public table/seq/view/matview and non-extension function owned by the migrator
  SELECT count(*) INTO n FROM (
     SELECT c.relowner AS o FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace s ON s.oid = c.relnamespace
      WHERE s.nspname = 'public' AND c.relkind IN ('r','p','S','v','m')
     UNION ALL
     SELECT p.proowner FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace s ON s.oid = p.pronamespace
      LEFT JOIN pg_catalog.pg_depend d ON d.classid = 'pg_catalog.pg_proc'::pg_catalog.regclass AND d.objid = p.oid AND d.deptype = 'e'
      WHERE s.nspname = 'public' AND d.objid IS NULL) x
   WHERE pg_catalog.pg_get_userbyid(o) <> mig;
  IF n > 0 THEN fails := fails || 'W05 owners'::text; RAISE NOTICE 'FAIL W05 % public objects not owned by migrator', n;
  ELSE RAISE NOTICE 'PASS W05 all public objects owned by migrator'; END IF;
  -- W06 = C05 attributes only (L94-97); arggon_app must exist after Day A (C05 dayB branch L87-88)
  IF pg_catalog.to_regrole('arggon_app') IS NULL THEN fails := fails || 'W06 arggon_app missing'::text;
    RAISE NOTICE 'FAIL W06 arggon_app missing after Day A';
  ELSE
    SELECT count(*) INTO n FROM pg_catalog.pg_roles WHERE rolname = 'arggon_app'
       AND (rolcanlogin OR rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls);
    IF n > 0 THEN fails := fails || 'W06 arggon_app elevated'::text; RAISE NOTICE 'FAIL W06 arggon_app has LOGIN/elevated attributes';
    ELSE RAISE NOTICE 'PASS W06 arggon_app exists, NOLOGIN, no elevated attrs'; END IF;
  END IF;
  -- W07 = C06 (L104-115): migrator CREATE on public, not only via PUBLIC
  IF NOT pg_catalog.has_schema_privilege(mig, 'public', 'CREATE') THEN fails := fails || 'W07 no CREATE on public'::text;
    RAISE NOTICE 'FAIL W07 migrator lacks CREATE on schema public';
  ELSIF pg_catalog.pg_has_role(mig, (SELECT nspowner FROM pg_catalog.pg_namespace WHERE nspname = 'public'), 'USAGE')
     OR EXISTS (SELECT 1 FROM pg_catalog.pg_namespace s, pg_catalog.aclexplode(coalesce(s.nspacl, pg_catalog.acldefault('n', s.nspowner))) a
                 WHERE s.nspname = 'public' AND a.privilege_type = 'CREATE' AND a.grantee <> 0
                   AND pg_catalog.pg_has_role(mig, a.grantee, 'USAGE')) THEN
    RAISE NOTICE 'PASS W07 migrator CREATE on public survives REVOKE FROM PUBLIC';
  ELSE fails := fails || 'W07 CREATE only via PUBLIC'::text;
    RAISE NOTICE 'FAIL W07 migrator CREATE on public only via PUBLIC';
  END IF;
  -- W08 = C10 (L141-144): no prepared transactions
  SELECT count(*) INTO n FROM pg_catalog.pg_prepared_xacts;
  IF n > 0 THEN fails := fails || 'W08 prepared xacts'::text; RAISE NOTICE 'FAIL W08 % prepared transactions', n;
  ELSE RAISE NOTICE 'PASS W08 no prepared transactions'; END IF;
  -- W09 = C20 (L230-234): every user trigger in public enabled 'O'
  SELECT count(*) INTO n FROM pg_catalog.pg_trigger tg JOIN pg_catalog.pg_class c ON c.oid = tg.tgrelid
    JOIN pg_catalog.pg_namespace s ON s.oid = c.relnamespace
   WHERE s.nspname = 'public' AND NOT tg.tgisinternal AND tg.tgenabled <> 'O';
  IF n > 0 THEN fails := fails || 'W09 disabled triggers'::text; RAISE NOTICE 'FAIL W09 % user triggers not ENABLED (O)', n;
  ELSE RAISE NOTICE 'PASS W09 all user triggers enabled'; END IF;
  -- W10 = C11 (L146-150): migration advisory keys free
  SELECT count(*) INTO n FROM pg_catalog.pg_locks WHERE locktype = 'advisory' AND classid = 0 AND objsubid = 1
     AND objid IN (7590001, 7590973, 7591003, 7591080);
  IF n > 0 THEN fails := fails || 'W10 advisory key held'::text; RAISE NOTICE 'FAIL W10 a migration advisory key is held';
  ELSE RAISE NOTICE 'PASS W10 migration advisory keys free'; END IF;
  IF pg_catalog.cardinality(fails) > 0 THEN RAISE EXCEPTION 'W3T VERIFY FAILED: %', pg_catalog.array_to_string(fails, '; '); END IF;
  RAISE NOTICE 'W3T VERIFY PASSED';
END $w3t$;
ROLLBACK;
