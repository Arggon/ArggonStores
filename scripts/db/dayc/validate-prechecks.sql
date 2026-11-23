









\set ON_ERROR_STOP 1
 SELECT pg_catalog.set_config('search_path', 'pg_catalog, public, pg_temp', false) AS sp \gset vp_
BEGIN READ ONLY;
SET LOCAL statement_timeout = '120s';
SET LOCAL lock_timeout = '2s';
SET LOCAL search_path = pg_catalog, public, pg_temp;  
SHOW search_path;
DO $vp$
DECLARE
  fails text[] := '{}'; n bigint; r record; q text; cols text; pcols text; joincond text; nn_cond text;
BEGIN
  RAISE NOTICE 'INFO V00 user=% now_utc=%', current_user, to_char(now() AT TIME ZONE 'UTC','YYYY-MM-DD HH24:MI:SS"Z"');
  
  SELECT count(*) INTO n FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
   WHERE c.relnamespace='public'::regnamespace AND (NOT i.indisvalid OR NOT i.indisready);
  IF n>0 THEN fails := fails || 'C07 invalid indexes'::text; RAISE NOTICE 'FAIL C07 % invalid/not-ready indexes', n;
  ELSE RAISE NOTICE 'PASS C07 no invalid indexes'; END IF;
  SELECT count(*) INTO n FROM pg_stat_progress_create_index;
  IF n>0 THEN fails := fails || 'C08 index build running'::text; RAISE NOTICE 'FAIL C08 % index builds in progress', n;
  ELSE RAISE NOTICE 'PASS C08 no index builds in progress'; END IF;
  SELECT count(*) INTO n FROM pg_stat_activity
   WHERE pid<>pg_backend_pid() AND datname=current_database() AND xact_start IS NOT NULL
     AND (now()-xact_start > interval '60 seconds' OR state LIKE 'idle in transaction%');
  IF n>0 THEN fails := fails || 'C09 long/idle xacts'::text; RAISE NOTICE 'FAIL C09 % transactions >60s or idle-in-transaction', n;
  ELSE RAISE NOTICE 'PASS C09 no long or idle-in-transaction sessions'; END IF;

  
  FOR r IN SELECT k.oid, k.conname, k.contype, k.conrelid, k.confrelid, k.conkey, k.confkey,
                  k.conrelid::regclass AS tbl
             FROM pg_constraint k WHERE k.connamespace='public'::regnamespace AND NOT k.convalidated
            ORDER BY 2 LOOP
    IF r.contype = 'c' THEN
      q := format('SELECT count(*) FROM %s WHERE (%s) IS FALSE', r.tbl, pg_get_expr((SELECT conbin FROM pg_constraint WHERE oid=r.oid), r.conrelid));
    ELSIF r.contype = 'f' THEN
      SELECT string_agg(format('c.%I = p.%I', a.attname, b.attname), ' AND ' ORDER BY x.ord),
             string_agg(format('c.%I IS NOT NULL', a.attname), ' AND ' ORDER BY x.ord)
        INTO joincond, nn_cond
        FROM unnest(r.conkey, r.confkey) WITH ORDINALITY AS x(ck, pk, ord)
        JOIN pg_attribute a ON a.attrelid=r.conrelid AND a.attnum=x.ck
        JOIN pg_attribute b ON b.attrelid=r.confrelid AND b.attnum=x.pk;
      q := format('SELECT count(*) FROM %s c WHERE %s AND NOT EXISTS (SELECT 1 FROM %s p WHERE %s)',
                  r.tbl, nn_cond, r.confrelid::regclass, joincond);
    ELSE
      RAISE NOTICE 'INFO VA  % on % (type %) not evaluated', r.conname, r.tbl, r.contype; CONTINUE;
    END IF;
    EXECUTE q INTO n;
    IF n>0 THEN fails := fails || ('VA '||r.conname); RAISE NOTICE 'FAIL VA % on %: % violating rows', r.conname, r.tbl, n;
    ELSE RAISE NOTICE 'PASS VA % on %: 0 violations', r.conname, r.tbl; END IF;
  END LOOP;
  IF NOT FOUND THEN RAISE NOTICE 'INFO VA no NOT VALID constraints present'; END IF;

  
  IF to_regclass('public."PaymentTransactions"') IS NOT NULL THEN
    EXECUTE 'SELECT count(*) FROM "PaymentTransactions" pt LEFT JOIN "EcommerceOrders" o ON o."Id"=pt."EcommerceOrderId"
              WHERE o."Id" IS NULL OR o."StoreId" IS NULL' INTO n;
    IF n>0 THEN fails := fails || 'VB1 payments without parent store'::text; RAISE NOTICE 'FAIL VB1 % PaymentTransactions whose parent order is missing or has NULL StoreId', n;
    ELSE RAISE NOTICE 'PASS VB1 every PaymentTransaction has a parent order with a StoreId'; END IF;
    EXECUTE 'SELECT count(*) FROM "PaymentTransactions" pt JOIN "EcommerceOrders" o ON o."Id"=pt."EcommerceOrderId"
              WHERE NOT EXISTS (SELECT 1 FROM "Stores" s WHERE s."Id"=o."StoreId")' INTO n;
    IF n>0 THEN fails := fails || 'VB1 parent store missing'::text; RAISE NOTICE 'FAIL VB1b % payments whose order StoreId is not in Stores', n;
    ELSE RAISE NOTICE 'PASS VB1b parent stores exist'; END IF;
    IF EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid='"PaymentTransactions"'::regclass AND attname='StoreId' AND NOT attisdropped) THEN
      EXECUTE 'SELECT count(*) FROM "PaymentTransactions" pt JOIN "EcommerceOrders" o ON o."Id"=pt."EcommerceOrderId"
                WHERE pt."StoreId" IS DISTINCT FROM o."StoreId"' INTO n;
      IF n>0 THEN fails := fails || 'VB1 StoreId mismatch/NULL'::text; RAISE NOTICE 'FAIL VB1c % payments with NULL or mismatched StoreId', n;
      ELSE RAISE NOTICE 'PASS VB1c StoreId column present and equals parent order StoreId on every row'; END IF;
    ELSE RAISE NOTICE 'INFO VB1c PaymentTransactions.StoreId not created yet (fill-trigger migration / M27 pending)'; END IF;
  END IF;

  
  IF EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid='"Stores"'::regclass AND attname='ReceptorDocNro' AND NOT attisdropped) THEN
    EXECUTE $q$SELECT count(*) FROM "Stores" WHERE
        ("ReceptorDocNro" IS NOT NULL AND "ReceptorDocNro" !~ '^[0-9]{1,11}$')
     OR ("ReceptorDocTipo" IS NOT NULL AND "ReceptorDocTipo" <= 0)
     OR ("ReceptorCondicionIvaId" IS NOT NULL AND "ReceptorCondicionIvaId" <= 0)
     OR ("ReceptorProfileVersion" < 0)
     OR ("ReceptorName" IS NOT NULL AND NOT char_length(btrim("ReceptorName")) BETWEEN 1 AND 200)
     OR NOT ((num_nulls("ReceptorConditionKey","ReceptorCondicionIvaId","ReceptorDocTipo","ReceptorDocNro","ReceptorName") IN (0,5)))$q$ INTO n;
    IF n>0 THEN fails := fails || 'VB2 receptor CHECKs'::text; RAISE NOTICE 'FAIL VB2 % Stores rows violate a #1266 CHECK', n;
    ELSE RAISE NOTICE 'PASS VB2 Stores satisfy all #1266 CHECKs'; END IF;
  ELSE RAISE NOTICE 'PASS VB2 receptor columns not created yet: 0 violations by construction (all start NULL / 0)'; END IF;

  
  FOR r IN SELECT t FROM unnest(ARRAY['OperationalPurgeAuthorizations','PlatformSubscriptionInvoices','PlatformSubscriptionCreditNotes','SubscriptionConstancias']) t LOOP
    IF to_regclass(format('public.%I', r.t)) IS NOT NULL THEN
      EXECUTE format('SELECT count(*) FROM public.%I', r.t) INTO n;
      RAISE NOTICE 'INFO VB3 % rows=% (expected 0 before its VALIDATE on prod; Part A judges violations)', r.t, n;
    END IF;
  END LOOP;

  IF cardinality(fails)>0 THEN RAISE EXCEPTION 'VALIDATE PRECHECK FAILED: %', array_to_string(fails,'; '); END IF;
  RAISE NOTICE 'VALIDATE PRECHECK PASSED';
END $vp$;
ROLLBACK;
