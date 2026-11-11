-- release-prechecks.sql  —  master..dev release (Day A / Day B), READ-ONLY.
--
-- Usage (as the MIGRATOR service principal, never Gonzalo's personal admin, never the API login):
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v phase=dayA -f release-prechecks.sql      -- before W1 (D2)
--   psql "$CONN" -X -v ON_ERROR_STOP=1 -v phase=dayB -f release-prechecks.sql      -- before W3 (Day B)
-- Optional: -v migrator=github-actions-arggonstores   (default shown)
--
-- Read-only: runs in BEGIN READ ONLY with statement_timeout 60s / lock_timeout 2s.
-- Takes only AccessShare locks (counts/duplicate scans). On a large prod DB the duplicate and
-- orphan scans are seq scans; at Oct-24 prod sizes they are instant [sizes UNVERIFIED for today].
-- Output: one NOTICE per check, PASS / FAIL / INFO. Exits non-zero (RAISE) if any FAIL.
-- Prints no secrets (no connection strings, no tokens, no role passwords).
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
/* Security P3-7: pin the session search_path BEFORE BEGIN; every pre-BEGIN call is pg_catalog-qualified */ SELECT pg_catalog.set_config('search_path', 'pg_catalog, public, pg_temp', false) AS sp, pg_catalog.set_config('rp.phase', :'phase', false) AS phase_set, pg_catalog.set_config('rp.migrator', :'migrator', false) AS migrator_set \gset rp_
BEGIN READ ONLY;
SET LOCAL statement_timeout = '60s';
SET LOCAL lock_timeout = '2s';
SET LOCAL search_path = pg_catalog, public, pg_temp;  -- Security P3-1: fixed path for every unqualified name (e.g. P01 __EFMigrationsHistory)
SHOW search_path;
DO $rp$
DECLARE
  phase     text := current_setting('rp.phase');
  migrator  text := current_setting('rp.migrator');
  expected  text;
  last_mig  text;
  fails     text[] := '{}';
  n         bigint;
  r         record;
  t         text;
  dup_sql   text;
BEGIN
  IF phase NOT IN ('dayA','dayB') THEN RAISE EXCEPTION 'phase must be dayA or dayB, got %', phase; END IF;
  expected := CASE phase WHEN 'dayA' THEN '20261023113542_AddAttentionAndRestoreIndexes'
                         ELSE '20261024180000_AddAppDbRole' END;

  RAISE NOTICE 'INFO C00 phase=% server=% current_user=% now_utc=%', phase, current_setting('server_version'),
     current_user, to_char(now() AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS"Z"');

  -- C01 PG16+ (prod B1ms PG16 per strategy; NULLS NOT DISTINCT / role-membership semantics assume 16+)
  IF current_setting('server_version_num')::int < 160000 THEN fails := fails || 'C01 server < 16'::text;
     RAISE NOTICE 'FAIL C01 server_version_num=%', current_setting('server_version_num');
  ELSE RAISE NOTICE 'PASS C01 server_version_num=%', current_setting('server_version_num'); END IF;

  -- C02 who is running it (prechecks are read-only: migrator SP or Entra admin per G7 are both fine;
  -- the MIGRATIONS themselves must run as the migrator SP)
  IF current_user <> migrator THEN
     RAISE NOTICE 'INFO C02 current_user=% (not the migrator %); checks below evaluate the migrator explicitly', current_user, migrator;
  ELSE RAISE NOTICE 'PASS C02 running as migrator'; END IF;

  -- C03 history head == expected
  SELECT max("MigrationId") INTO last_mig FROM "__EFMigrationsHistory";
  SELECT count(*) INTO n FROM "__EFMigrationsHistory";
  IF last_mig IS DISTINCT FROM expected THEN fails := fails || 'C03 history head'::text;
     RAISE NOTICE 'FAIL C03 history head=% (rows=%) expected=%', last_mig, n, expected;
  ELSE RAISE NOTICE 'PASS C03 history head=% rows=%', last_mig, n; END IF;

  -- C04 G6-style ownership: every public table/seq/view/matview/function owned by the migrator
  SELECT count(*) INTO n FROM (
     SELECT c.relowner AS o FROM pg_class c JOIN pg_namespace s ON s.oid=c.relnamespace
      WHERE s.nspname='public' AND c.relkind IN ('r','p','S','v','m')
     UNION ALL
     SELECT p.proowner FROM pg_proc p JOIN pg_namespace s ON s.oid=p.pronamespace
      LEFT JOIN pg_depend d ON d.objid=p.oid AND d.deptype='e'
      WHERE s.nspname='public' AND d.objid IS NULL) x
   WHERE pg_get_userbyid(o) <> migrator;
  IF n > 0 THEN fails := fails || 'C04 owners'::text;
     RAISE NOTICE 'FAIL C04 % public objects not owned by migrator (run d1-owner-*/G6 transfer first)', n;
     FOR r IN SELECT pg_get_userbyid(o) AS owner, count(*) c FROM (
        SELECT c.relowner o FROM pg_class c JOIN pg_namespace s ON s.oid=c.relnamespace WHERE s.nspname='public' AND c.relkind IN ('r','p','S','v','m')
        UNION ALL SELECT p.proowner FROM pg_proc p JOIN pg_namespace s ON s.oid=p.pronamespace
          LEFT JOIN pg_depend d ON d.objid=p.oid AND d.deptype='e' WHERE s.nspname='public' AND d.objid IS NULL) x
        GROUP BY 1 ORDER BY 2 DESC LOOP
       RAISE NOTICE '     owner=% objects=%', r.owner, r.c; END LOOP;
  ELSE RAISE NOTICE 'PASS C04 all public objects owned by migrator'; END IF;

  -- C05 arggon_app / CREATEROLE (M04 creates arggon_app only if missing; needs CREATEROLE then)
  IF to_regrole('arggon_app') IS NULL THEN
     IF phase='dayB' THEN fails := fails || 'C05 arggon_app missing on dayB'::text;
        RAISE NOTICE 'FAIL C05 arggon_app missing after Day A';
     ELSIF (SELECT rolcreaterole FROM pg_roles WHERE rolname=migrator) THEN
        RAISE NOTICE 'PASS C05 arggon_app absent; migrator has CREATEROLE (M04 will create it)';
     ELSE fails := fails || 'C05 no CREATEROLE'::text;
        RAISE NOTICE 'FAIL C05 arggon_app absent and migrator lacks CREATEROLE (pre-create role or grant CREATEROLE — DevOps/Gonzalo)';
     END IF;
  ELSE
     SELECT count(*) INTO n FROM pg_roles WHERE rolname='arggon_app' AND (rolcanlogin OR rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls);
     IF n>0 THEN fails := fails || 'C05 arggon_app elevated'::text; RAISE NOTICE 'FAIL C05 arggon_app has LOGIN/elevated attributes';
     ELSE RAISE NOTICE 'PASS C05 arggon_app exists, NOLOGIN, no elevated attrs'; END IF;
  END IF;
  -- membership shape (PG16 implicit ADMIN grant to the creator shows up here; see plan §Q-check-app-role)
  FOR r IN SELECT pg_get_userbyid(m.member) mem, m.admin_option a, m.inherit_option i, m.set_option s
             FROM pg_auth_members m WHERE m.roleid = to_regrole('arggon_app') LOOP
     RAISE NOTICE 'INFO C05m arggon_app member=% admin=% inherit=% set=%', r.mem, r.a, r.i, r.s; END LOOP;

  -- C06 migrator can CREATE in public, and holds it NOT only via PUBLIC (M39 revokes CREATE FROM PUBLIC)
  IF NOT has_schema_privilege(migrator, 'public', 'CREATE') THEN fails := fails || 'C06 no CREATE on public'::text;
     RAISE NOTICE 'FAIL C06 migrator lacks CREATE on schema public';
  ELSIF pg_has_role(migrator, (SELECT nspowner FROM pg_namespace WHERE nspname='public'), 'USAGE')
     OR EXISTS (SELECT 1 FROM pg_namespace s, aclexplode(coalesce(s.nspacl, acldefault('n', s.nspowner))) a
                 WHERE s.nspname='public' AND a.privilege_type='CREATE' AND a.grantee<>0
                   AND pg_has_role(migrator, a.grantee, 'USAGE')) THEN
     RAISE NOTICE 'PASS C06 migrator CREATE on public survives REVOKE FROM PUBLIC (owner=%)',
        (SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname='public');
  ELSE fails := fails || 'C06 CREATE only via PUBLIC'::text;
     RAISE NOTICE 'FAIL C06 migrator CREATE on public only via PUBLIC; M39 (#1202) would strip it mid-batch';
  END IF;

  -- C07 invalid indexes (a leftover INVALID index makes IF NOT EXISTS CIC skip, then asserts fail)
  SELECT count(*) INTO n FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_namespace s ON s.oid=c.relnamespace
   WHERE s.nspname='public' AND (NOT i.indisvalid OR NOT i.indisready);
  IF n>0 THEN fails := fails || 'C07 invalid indexes'::text; RAISE NOTICE 'FAIL C07 % invalid/not-ready indexes in public', n;
     FOR r IN SELECT c.relname FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_namespace s ON s.oid=c.relnamespace
               WHERE s.nspname='public' AND (NOT i.indisvalid OR NOT i.indisready) LOOP RAISE NOTICE '     %', r.relname; END LOOP;
  ELSE RAISE NOTICE 'PASS C07 no invalid indexes'; END IF;

  -- C08 no CREATE INDEX in progress
  SELECT count(*) INTO n FROM pg_stat_progress_create_index;
  IF n>0 THEN fails := fails || 'C08 index build in progress'::text; RAISE NOTICE 'FAIL C08 % index builds in progress', n;
  ELSE RAISE NOTICE 'PASS C08 no index builds in progress'; END IF;

  -- C09 old / idle-in-transaction sessions (CIC waits for them with lock_timeout 0; DDL queues behind them)
  SELECT count(*) INTO n FROM pg_stat_activity
   WHERE pid<>pg_backend_pid() AND datname=current_database() AND xact_start IS NOT NULL
     AND (now()-xact_start > interval '60 seconds' OR state LIKE 'idle in transaction%');
  IF n>0 THEN fails := fails || 'C09 long/idle xacts'::text; RAISE NOTICE 'FAIL C09 % transactions >60s or idle-in-transaction', n;
     FOR r IN SELECT pid, usename, application_name, state, now()-xact_start age FROM pg_stat_activity
               WHERE pid<>pg_backend_pid() AND datname=current_database() AND xact_start IS NOT NULL
                 AND (now()-xact_start > interval '60 seconds' OR state LIKE 'idle in transaction%') LOOP
       RAISE NOTICE '     pid=% user=% app=% state=% age=%', r.pid, r.usename, r.application_name, r.state, r.age; END LOOP;
  ELSE RAISE NOTICE 'PASS C09 no long or idle-in-transaction sessions'; END IF;

  -- C10 prepared transactions
  SELECT count(*) INTO n FROM pg_prepared_xacts;
  IF n>0 THEN fails := fails || 'C10 prepared xacts'::text; RAISE NOTICE 'FAIL C10 % prepared transactions', n;
  ELSE RAISE NOTICE 'PASS C10 no prepared transactions'; END IF;

  -- C11 migration advisory keys not held (M05 7590001, M26 7590973, M14 7591003, M12 7591080)
  SELECT count(*) INTO n FROM pg_locks WHERE locktype='advisory' AND classid=0 AND objsubid=1
     AND objid IN (7590001, 7590973, 7591003, 7591080);
  IF n>0 THEN fails := fails || 'C11 advisory key held'::text; RAISE NOTICE 'FAIL C11 a migration advisory key is held (another migrator/backfill running?)';
  ELSE RAISE NOTICE 'PASS C11 migration advisory keys free'; END IF;

  -- C12 other sessions' locks on the tables this phase alters (INFO; app traffic holds short RowExclusive)
  FOR r IN SELECT c.relname, l.mode, count(*) c FROM pg_locks l JOIN pg_class c ON c.oid=l.relation
            WHERE l.pid<>pg_backend_pid() AND l.database=(SELECT oid FROM pg_database WHERE datname=current_database())
              AND c.relname IN ('Products','Categories','StoreProducts','EcommerceOrders','EcommerceOrderItems',
                  'PaymentTransactions','WebhookEvents','Stores','StoreSettings','Sales','StockMovements')
            GROUP BY 1,2 ORDER BY 1 LOOP
     RAISE NOTICE 'INFO C12 lock rel=% mode=% n=%', r.relname, r.mode, r.c; END LOOP;

  -- C13 sizes of existing tables touched by the batch (what to MEASURE; no row counts are assumed)
  FOR r IN SELECT c.relname, c.reltuples::bigint est, pg_size_pretty(pg_total_relation_size(c.oid)) sz,
                  coalesce(st.n_live_tup,0) live, st.last_analyze, st.last_autoanalyze
             FROM pg_class c JOIN pg_namespace s ON s.oid=c.relnamespace
             LEFT JOIN pg_stat_user_tables st ON st.relid=c.oid
            WHERE s.nspname='public' AND c.relkind='r'
              AND c.relname IN ('Products','Categories','StoreProducts','EcommerceOrders','EcommerceOrderItems',
                  'PaymentTransactions','WebhookEvents','Stores','StoreSettings','Sales','StockMovements',
                  'StoreSubscriptions','StoreSubscriptionEvents','Users')
            ORDER BY pg_total_relation_size(c.oid) DESC LOOP
     RAISE NOTICE 'INFO C13 size rel=% reltuples=% live=% total=% analyzed=%', r.relname, r.est, r.live, r.sz,
        coalesce(r.last_analyze, r.last_autoanalyze); END LOOP;
  -- exact counts for the hot backfill targets (seq scans; fine at small sizes)
  FOREACH t IN ARRAY ARRAY['Products','Categories','StoreProducts','EcommerceOrderItems','PaymentTransactions','WebhookEvents','Stores'] LOOP
     IF to_regclass(format('public.%I', t)) IS NOT NULL THEN
        EXECUTE format('SELECT count(*) FROM public.%I', t) INTO n;
        RAISE NOTICE 'INFO C13c count %=%', t, n; END IF; END LOOP;

  -- C14 M05 (#1080 UX PaymentTransactions(Provider, ProviderPaymentId)) duplicate pre-check
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name='PaymentTransactions' AND column_name='ProviderPaymentId') THEN
     EXECUTE 'SELECT count(*) FROM (SELECT 1 FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NOT NULL
               GROUP BY "Provider","ProviderPaymentId" HAVING count(*)>1) d' INTO n;
     IF n>0 THEN fails := fails || 'C14 dup ProviderPaymentId'::text; RAISE NOTICE 'FAIL C14 % duplicate (Provider,ProviderPaymentId) groups (M05 would fail)', n;
     ELSE RAISE NOTICE 'PASS C14 no duplicate (Provider,ProviderPaymentId)'; END IF;
     EXECUTE 'SELECT count(*) FROM "PaymentTransactions" WHERE "ProviderPaymentId" IS NULL' INTO n;
     RAISE NOTICE 'INFO C14b PaymentTransactions with NULL ProviderPaymentId=% (M05 gate: payment-id backfill must have run; Gonzalo sign-off)', n;
     RAISE NOTICE 'INFO C14c UX_PaymentTransactions_Provider_ProviderPaymentId present=%',
        to_regclass('public."UX_PaymentTransactions_Provider_ProviderPaymentId"') IS NOT NULL;
  ELSE RAISE NOTICE 'INFO C14 PaymentTransactions.ProviderPaymentId column absent'; END IF;

  -- C15 M18 StoreSettings.MercadoPagoUserId duplicates
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name='StoreSettings' AND column_name='MercadoPagoUserId') THEN
     EXECUTE 'SELECT count(*) FROM (SELECT 1 FROM "StoreSettings" WHERE "MercadoPagoUserId" IS NOT NULL
               GROUP BY "MercadoPagoUserId" HAVING count(*)>1) d' INTO n;
     IF n>0 THEN fails := fails || 'C15 dup MercadoPagoUserId'::text; RAISE NOTICE 'FAIL C15 % duplicate MercadoPagoUserId groups (M18 would fail)', n;
     ELSE RAISE NOTICE 'PASS C15 no duplicate MercadoPagoUserId'; END IF;
  ELSE RAISE NOTICE 'INFO C15 StoreSettings.MercadoPagoUserId column absent'; END IF;

  -- C16 M26 platform WebhookEvents (StoreId NULL) duplicate (Provider, ProviderReference)
  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name='WebhookEvents' AND column_name='ProviderReference') THEN
     EXECUTE 'SELECT count(*) FROM (SELECT 1 FROM "WebhookEvents" WHERE "StoreId" IS NULL
               GROUP BY "Provider","ProviderReference" HAVING count(*)>1) d' INTO n;
     IF n>0 THEN fails := fails || 'C16 dup platform webhook'::text; RAISE NOTICE 'FAIL C16 % duplicate platform webhook groups (M26 would fail)', n;
     ELSE RAISE NOTICE 'PASS C16 no duplicate platform WebhookEvents'; END IF;
  ELSE RAISE NOTICE 'INFO C16 WebhookEvents.ProviderReference column absent'; END IF;

  -- C17 #1036 (M27) PaymentTransactions without a parent order -> StoreId backfill would leave NULL and fail closed
  IF to_regclass('public."PaymentTransactions"') IS NOT NULL THEN
     EXECUTE 'SELECT count(*) FROM "PaymentTransactions" pt WHERE NOT EXISTS
               (SELECT 1 FROM "EcommerceOrders" o WHERE o."Id" = pt."EcommerceOrderId")' INTO n;
     IF n>0 THEN fails := fails || 'C17 orphan payments'::text; RAISE NOTICE 'FAIL C17 % PaymentTransactions without EcommerceOrder (M27 fails closed)', n;
     ELSE RAISE NOTICE 'PASS C17 every PaymentTransaction has a parent order'; END IF;
  END IF;

  -- C18 M07 CHECK QuantityRestored between 0 and Quantity: rows with Quantity < 0 would violate it
  IF to_regclass('public."EcommerceOrderItems"') IS NOT NULL THEN
     EXECUTE 'SELECT count(*) FROM "EcommerceOrderItems" WHERE "Quantity" < 0' INTO n;
     IF n>0 THEN fails := fails || 'C18 negative quantity'::text; RAISE NOTICE 'FAIL C18 % EcommerceOrderItems with Quantity<0 (M07 CHECK)', n;
     ELSE RAISE NOTICE 'PASS C18 no negative EcommerceOrderItems.Quantity'; END IF;
  END IF;

  -- C19 M01 (#729) backfill preview (Day A only): same buckets the migration NOTICEs
  IF phase='dayA' AND to_regclass('public."StoreProducts"') IS NOT NULL THEN
     EXECUTE 'SELECT count(*) FILTER (WHERE k=1) AS single, count(*) FILTER (WHERE k>1) AS multi, count(*) FILTER (WHERE k=0) AS unlinked
                FROM (SELECT p."Id", (SELECT count(DISTINCT sp."StoreId") FROM "StoreProducts" sp
                                       WHERE sp."ProductId"=p."Id" AND sp."IsActive") k FROM "Products" p) x'
        INTO r;
     RAISE NOTICE 'INFO C19 M01 preview products single-store=% multi-store=% unlinked=% (compare with M01 NOTICE)', r.single, r.multi, r.unlinked;
  END IF;

  -- C20 triggers disabled / NOT VALID constraints left over
  SELECT count(*) INTO n FROM pg_trigger tg JOIN pg_class c ON c.oid=tg.tgrelid JOIN pg_namespace s ON s.oid=c.relnamespace
   WHERE s.nspname='public' AND NOT tg.tgisinternal AND tg.tgenabled <> 'O';
  IF n>0 THEN fails := fails || 'C20 disabled triggers'::text; RAISE NOTICE 'FAIL C20 % user triggers not ENABLED (O)', n;
  ELSE RAISE NOTICE 'PASS C20 all user triggers enabled'; END IF;
  SELECT count(*) INTO n FROM pg_constraint k JOIN pg_namespace s ON s.oid=k.connamespace WHERE s.nspname='public' AND NOT k.convalidated;
  IF n>0 THEN RAISE NOTICE 'INFO C20b % NOT VALID constraints in public before the run', n;
  ELSE RAISE NOTICE 'PASS C20b no NOT VALID constraints'; END IF;

  -- C21 Day B: objects that must NOT exist yet (someone hand-applied later migrations?)
  IF phase='dayB' THEN
     IF EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace s ON s.oid=p.pronamespace WHERE s.nspname='public' AND p.proname='purge_authorization_mint')
        OR to_regclass('public."PlatformSubscriptionInvoices"') IS NOT NULL THEN
        fails := fails || 'C21 later objects present'::text;
        RAISE NOTICE 'FAIL C21 Day-B objects already exist although history head is %', last_mig;
     ELSE RAISE NOTICE 'PASS C21 no Day-B objects present yet'; END IF;
  END IF;

  -- C22 settings and replication slots (INFO)
  RAISE NOTICE 'INFO C22 session-start defaults lock_timeout=% statement_timeout=% idle_in_xact_timeout=% max_connections=%',
     (SELECT reset_val FROM pg_settings WHERE name='lock_timeout'), (SELECT reset_val FROM pg_settings WHERE name='statement_timeout'),
     (SELECT reset_val FROM pg_settings WHERE name='idle_in_transaction_session_timeout'), current_setting('max_connections');
  FOR r IN SELECT coalesce(pg_get_userbyid(nullif(setrole,0)),'ALL') rl, array_to_string(setconfig, ',') cfg
             FROM pg_db_role_setting WHERE setdatabase IN (0,(SELECT oid FROM pg_database WHERE datname=current_database())) LOOP
     RAISE NOTICE 'INFO C22r per-role/db setting role=% %', r.rl, r.cfg; END LOOP;
  FOR r IN SELECT slot_name, slot_type, active FROM pg_replication_slots LOOP
     RAISE NOTICE 'INFO C22 replication slot=% type=% active=%', r.slot_name, r.slot_type, r.active; END LOOP;

  IF cardinality(fails) > 0 THEN
     RAISE EXCEPTION 'RELEASE PRECHECK % FAILED: %', phase, array_to_string(fails, '; ');
  END IF;
  RAISE NOTICE 'RELEASE PRECHECK % PASSED', phase;
END $rp$;
ROLLBACK;
