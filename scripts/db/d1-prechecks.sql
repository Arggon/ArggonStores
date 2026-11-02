-- D1 pre-checks (ArggonStores Data). READ-ONLY. Source: origin/dev fd459434 migrations + PosDbContextModelSnapshot.
-- D1 = 20261022142715_AddMercadoPagoOAuthStates .. 20261023113542_AddAttentionAndRestoreIndexes.
-- REFERENCE-ONLY: D1 shipped via release/d1-966 / #968 (2026-10). Keep for audit and as a template for
-- future pre/post gates; do not treat this file as a pending live D1 gate.
-- Run: psql "$CONN" -X -v ON_ERROR_STOP=1 [-v phase=post] -f d1-prechecks.sql
--   phase=pre  (default): expect last migration 20261016184042_AddSaleCustomer
--   phase=post          : expect last migration 20261023113542_AddAttentionAndRestoreIndexes
-- Sizing SELECTs print first (INFO). The check block then prints one NOTICE per check and an exception if any check is FAIL, so psql exits 3 (gate = fail on non-zero exit).
-- Writes nothing: results are RAISE NOTICE lines 'Cnn <check> | PASS/FAIL/INFO | detail | expected: ...'.
\set ON_ERROR_STOP on
\if :{?phase}
\else
\set phase pre
\endif
BEGIN READ ONLY;
SET LOCAL statement_timeout = '120s';
SET LOCAL lock_timeout = '2s';
SELECT set_config('d1.phase', :'phase', true);
DO $$BEGIN IF current_setting('d1.phase') NOT IN ('pre','post') THEN
  RAISE EXCEPTION 'invalid -v phase=% (use pre or post)', current_setting('d1.phase'); END IF; END$$;

-- Sizing (INFO, judged by hand: Sales size sets the non-concurrent IX_Sales_OrderId build time)
SELECT c.relname AS "table", s.n_live_tup AS est_rows, pg_size_pretty(pg_total_relation_size(c.oid)) AS total_size,
       s.last_autoanalyze, s.last_analyze
FROM pg_class c JOIN pg_stat_user_tables s ON s.relid = c.oid
WHERE c.relname IN ('Sales','EcommerceOrders','PaymentTransactions','StockMovements','Products','Categories','StoreProducts','WebhookEvents','Users','Stores')
ORDER BY pg_total_relation_size(c.oid) DESC;
SELECT 'Sales Ecommerce rows backfilled by D1' AS info, count(*) FROM "Sales" s
 WHERE s."Source"='Ecommerce' AND EXISTS (SELECT 1 FROM "EcommerceOrders" o WHERE o."Id"=s."ExternalId");
SELECT pg_size_pretty(pg_database_size(current_database())) AS db_size, current_user, now() AS checked_at;

DO $$
DECLARE
  phase text := current_setting('d1.phase');
  v_num int := current_setting('server_version_num')::int;
  v_last text; v_cnt bigint; v_txt text; res text[] := '{}'; i int; fails text;
  has_orderid bool; has_reason bool; has_refund bool; has_att bool;
  pending text[] := ARRAY['20261022142715_AddMercadoPagoOAuthStates','20261022151728_AddSaleOrderIdUniqueIndex',
    '20261023113524_AddPaymentIdsAndOrderAttention','20261023113530_ValidatePaymentIdConstraints',
    '20261023113542_AddAttentionAndRestoreIndexes'];
BEGIN
  -- C01 server version: >= 11 needed (constant-default ADD COLUMN without rewrite); prod reported 16.
  res := res || ARRAY[['C01 server_version',
    CASE WHEN v_num >= 110000 THEN 'PASS' ELSE 'FAIL' END, current_setting('server_version'), '>= 11 (prod: 16.x)']];

  -- C02 last applied migration
  SELECT max("MigrationId") INTO v_last FROM "__EFMigrationsHistory";
  res := res || ARRAY[['C02 last_migration',
    CASE WHEN v_last = CASE phase WHEN 'post' THEN '20261023113542_AddAttentionAndRestoreIndexes' ELSE '20261016184042_AddSaleCustomer' END
         THEN 'PASS' ELSE 'FAIL' END, v_last,
    CASE phase WHEN 'post' THEN '20261023113542_AddAttentionAndRestoreIndexes' ELSE '20261016184042_AddSaleCustomer' END]];

  -- C03 none/all of the D1 set applied, nothing past D1 applied
  SELECT count(*) INTO v_cnt FROM "__EFMigrationsHistory" WHERE "MigrationId" = ANY(pending);
  res := res || ARRAY[['C03 d1_set_applied_count',
    CASE WHEN v_cnt = CASE phase WHEN 'post' THEN 5 ELSE 0 END THEN 'PASS' ELSE 'FAIL' END, v_cnt::text,
    CASE phase WHEN 'post' THEN '5' ELSE '0' END]];
  SELECT count(*) INTO v_cnt FROM "__EFMigrationsHistory" WHERE "MigrationId" > '20261023113542_AddAttentionAndRestoreIndexes';
  res := res || ARRAY[['C04 nothing_after_d1_applied', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];

  -- C05 Sales: rows the AddSaleOrderIdUniqueIndex backfill sets OrderId := ExternalId for, grouped by the
  -- future key. IX_Sales_ExternalId is unique, so expected 0; this proves it on the live data.
  SELECT count(*) INTO v_cnt FROM (
    SELECT s."ExternalId" FROM "Sales" s
    WHERE s."Source" = 'Ecommerce' AND EXISTS (SELECT 1 FROM "EcommerceOrders" o WHERE o."Id" = s."ExternalId")
    GROUP BY s."ExternalId" HAVING count(*) > 1) d;
  res := res || ARRAY[['C05 dup Sales backfill key (IX_Sales_OrderId)', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' duplicate keys', '0']];

  -- C06 Sales.ExternalId unique index present and valid (the reason C05 must be 0)
  SELECT count(*) INTO v_cnt FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
   WHERE c.relname='IX_Sales_ExternalId' AND i.indisunique AND i.indisvalid;
  res := res || ARRAY[['C06 IX_Sales_ExternalId unique+valid', CASE WHEN v_cnt=1 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '1']];

  -- C07 Sales.OrderId (column exists only post-D1 or after a half-applied run)
  SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='Sales' AND column_name='OrderId') INTO has_orderid;
  IF has_orderid THEN
    EXECUTE 'SELECT count(*) FROM (SELECT "OrderId" FROM "Sales" WHERE "OrderId" IS NOT NULL GROUP BY 1 HAVING count(*)>1) d' INTO v_cnt;
    res := res || ARRAY[['C07 dup Sales.OrderId', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' duplicate OrderIds', '0']];
  ELSE
    res := res || ARRAY[['C07 dup Sales.OrderId', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'column absent (pre-D1)', 'pre: absent; post: 0 dups']];
  END IF;

  -- C08 StockMovements partial unique (EcommerceOrderId, ProductId, Reason) WHERE Reason = 1
  SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='StockMovements' AND column_name='Reason') INTO has_reason;
  IF has_reason THEN
    EXECUTE 'SELECT count(*) FROM (SELECT 1 FROM "StockMovements" WHERE "Reason" = 1 AND "EcommerceOrderId" IS NOT NULL GROUP BY "EcommerceOrderId","ProductId","Reason" HAVING count(*)>1) d' INTO v_cnt;
    res := res || ARRAY[['C08 dup StockMovements (EcommerceOrderId,ProductId,Reason) WHERE Reason=1', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' duplicate keys', '0']];
  ELSE
    res := res || ARRAY[['C08 dup StockMovements (EcommerceOrderId,ProductId,Reason) WHERE Reason=1', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'columns absent (pre-D1): new columns default Reason=0, cannot collide', 'pre: absent; post: 0 dups']];
  END IF;

  -- C09 MercadoPagoOAuthStates unique StateHash/TicketHash: table is created by D1, must not pre-exist
  IF to_regclass('public."MercadoPagoOAuthStates"') IS NULL THEN
    res := res || ARRAY[['C09 MercadoPagoOAuthStates', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'table absent', 'pre: absent; post: present, 0 dups']];
  ELSE
    EXECUTE 'SELECT (SELECT count(*) FROM (SELECT 1 FROM "MercadoPagoOAuthStates" GROUP BY "StateHash" HAVING count(*)>1) a) + (SELECT count(*) FROM (SELECT 1 FROM "MercadoPagoOAuthStates" GROUP BY "TicketHash" HAVING count(*)>1) b)' INTO v_cnt;
    res := res || ARRAY[['C09 MercadoPagoOAuthStates', CASE WHEN phase='pre' THEN 'FAIL' WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END,
      'table present, '||v_cnt||' dup hashes', 'pre: absent; post: present, 0 dups']];
  END IF;

  -- C10 rows that would fail ValidatePaymentIdConstraints (only meaningful once the columns exist)
  SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='PaymentTransactions' AND column_name='RefundedAmount') INTO has_refund;
  SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='EcommerceOrders' AND column_name='AttentionResolvedBy') INTO has_att;
  IF has_refund AND has_att THEN
    EXECUTE $q$SELECT (SELECT count(*) FROM "PaymentTransactions" WHERE NOT ("RefundedAmount" IS NULL OR ("RefundedAmount" >= 0 AND "RefundedAmount" <= "Amount")))
                   + (SELECT count(*) FROM "EcommerceOrders" WHERE NOT ("AttentionResolvedAt" IS NULL OR "AttentionResolvedAt" >= "AttentionRaisedAt"))
                   + (SELECT count(*) FROM "EcommerceOrders" o WHERE o."AttentionResolvedBy" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "Users" u WHERE u."Id"=o."AttentionResolvedBy"))$q$ INTO v_cnt;
    res := res || ARRAY[['C10 rows violating CK/FK validated by D1', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];
    SELECT count(*) INTO v_cnt FROM pg_constraint WHERE conname IN ('CK_PaymentTransactions_RefundedAmount','CK_EcommerceOrders_AttentionResolvedAfterRaised','FK_EcommerceOrders_Users_AttentionResolvedBy') AND NOT convalidated;
    res := res || ARRAY[['C11 D1 constraints still NOT VALID', CASE WHEN phase='post' AND v_cnt>0 THEN 'FAIL' ELSE 'PASS' END, v_cnt::text, 'post: 0']];
  ELSE
    res := res || ARRAY[['C10 rows violating CK/FK validated by D1', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'columns absent (pre-D1)', 'pre: absent; post: 0']];
  END IF;

  -- C12 invalid indexes anywhere (incl. leftover *_inv786 copies)
  SELECT count(*), string_agg(c.relname, ', ') INTO v_cnt, v_txt FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid WHERE NOT i.indisvalid OR NOT i.indisready;
  res := res || ARRAY[['C12 invalid indexes', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'none'), '0']];

  -- C13 post: the 4 indexes D1 builds exist and are valid
  SELECT count(*) INTO v_cnt FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
   WHERE c.relname IN ('IX_Sales_OrderId','IX_EcommerceOrders_StoreId_AttentionReason','IX_EcommerceOrders_AttentionResolvedBy','IX_StockMovements_EcommerceOrderId_ProductId_Reason') AND i.indisvalid;
  res := res || ARRAY[['C13 D1 indexes valid', CASE WHEN v_cnt = CASE phase WHEN 'post' THEN 4 ELSE 0 END THEN 'PASS'
      WHEN phase='pre' THEN 'INFO' ELSE 'FAIL' END, v_cnt||' of 4', 'pre: 0 (INFO if a job pre-built some); post: 4']];

  -- C14 advisory lock 7590001 (backfill-payment-ids job / D1 index migrations) not held in THIS
  -- database. pg_locks is cluster-wide, but session advisory locks are database-scoped (a holder in
  -- another database on the same server does not block this DB and must not fail the gate). Same
  -- current_database() scoping as C16/C17.
  SELECT count(*) INTO v_cnt FROM pg_locks
   WHERE locktype='advisory' AND objid=7590001 AND granted
     AND database = (SELECT oid FROM pg_database WHERE datname = current_database());
  res := res || ARRAY[['C14 advisory lock 7590001 free', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' holders', '0']];
  SELECT count(*) INTO v_cnt FROM pg_stat_progress_create_index p JOIN pg_class c ON c.oid=p.relid WHERE c.relname IN ('Sales','EcommerceOrders','StockMovements','PaymentTransactions');
  res := res || ARRAY[['C15 no CREATE INDEX in progress', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];

  -- C16 long transactions (> 1 min, other sessions). CONCURRENTLY waits for every older txn.
  SELECT count(*), string_agg(pid||':'||coalesce(usename,'?')||':'||state||':'||date_trunc('second', now()-xact_start), '; ')
    INTO v_cnt, v_txt FROM pg_stat_activity
   WHERE xact_start < now() - interval '1 minute' AND datname = current_database() AND pid <> pg_backend_pid() AND backend_type='client backend';
  res := res || ARRAY[['C16 txns older than 1 min', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'none'), '0 (judge by hand right before the window)']];
  -- C17 scoped to this database (CONCURRENTLY only waits on same-DB snapshots); excludes this session.
  SELECT count(*) INTO v_cnt FROM pg_stat_activity WHERE state IN ('idle in transaction','idle in transaction (aborted)') AND datname = current_database() AND pid <> pg_backend_pid();
  res := res || ARRAY[['C17 idle in transaction sessions', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];

  -- C18 locks held/waited by other sessions on D1 tables
  SELECT count(*), string_agg(DISTINCT l.relation::regclass::text||' '||l.mode||CASE WHEN l.granted THEN '' ELSE ' (waiting)' END, '; ')
    INTO v_cnt, v_txt FROM pg_locks l
   WHERE l.pid <> pg_backend_pid() AND l.relation IN (SELECT oid FROM pg_class WHERE relnamespace='public'::regnamespace
         AND relname IN ('Sales','EcommerceOrders','StockMovements','PaymentTransactions','Stores','Users'))
     AND l.mode NOT IN ('AccessShareLock','RowShareLock','RowExclusiveLock');
  res := res || ARRAY[['C18 strong locks on D1 tables', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'none'), '0 (ordinary DML locks ignored)']];

  FOR i IN 1..coalesce(array_length(res,1),0) LOOP
    RAISE NOTICE '% | % | % | expected: %', res[i][1], res[i][2], res[i][3], res[i][4];
    IF res[i][2]='FAIL' THEN fails := coalesce(fails||', ','')||res[i][1]; END IF;
  END LOOP;
  IF fails IS NOT NULL THEN RAISE EXCEPTION 'D1 % checks: FAIL (%)', phase, fails; END IF;
  RAISE NOTICE 'D1 % checks: ALL PASS', phase;
END $$;
ROLLBACK;
