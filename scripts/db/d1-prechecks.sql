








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
  
  res := res || ARRAY[['C01 server_version',
    CASE WHEN v_num >= 110000 THEN 'PASS' ELSE 'FAIL' END, current_setting('server_version'), '>= 11 (prod: 16.x)']];

  
  SELECT max("MigrationId") INTO v_last FROM "__EFMigrationsHistory";
  res := res || ARRAY[['C02 last_migration',
    CASE WHEN v_last = CASE phase WHEN 'post' THEN '20261023113542_AddAttentionAndRestoreIndexes' ELSE '20261016184042_AddSaleCustomer' END
         THEN 'PASS' ELSE 'FAIL' END, v_last,
    CASE phase WHEN 'post' THEN '20261023113542_AddAttentionAndRestoreIndexes' ELSE '20261016184042_AddSaleCustomer' END]];

  
  SELECT count(*) INTO v_cnt FROM "__EFMigrationsHistory" WHERE "MigrationId" = ANY(pending);
  res := res || ARRAY[['C03 d1_set_applied_count',
    CASE WHEN v_cnt = CASE phase WHEN 'post' THEN 5 ELSE 0 END THEN 'PASS' ELSE 'FAIL' END, v_cnt::text,
    CASE phase WHEN 'post' THEN '5' ELSE '0' END]];
  SELECT count(*) INTO v_cnt FROM "__EFMigrationsHistory" WHERE "MigrationId" > '20261023113542_AddAttentionAndRestoreIndexes';
  res := res || ARRAY[['C04 nothing_after_d1_applied', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];

  
  
  SELECT count(*) INTO v_cnt FROM (
    SELECT s."ExternalId" FROM "Sales" s
    WHERE s."Source" = 'Ecommerce' AND EXISTS (SELECT 1 FROM "EcommerceOrders" o WHERE o."Id" = s."ExternalId")
    GROUP BY s."ExternalId" HAVING count(*) > 1) d;
  res := res || ARRAY[['C05 dup Sales backfill key (IX_Sales_OrderId)', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' duplicate keys', '0']];

  
  SELECT count(*) INTO v_cnt FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
   WHERE c.relname='IX_Sales_ExternalId' AND i.indisunique AND i.indisvalid;
  res := res || ARRAY[['C06 IX_Sales_ExternalId unique+valid', CASE WHEN v_cnt=1 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '1']];

  
  SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='Sales' AND column_name='OrderId') INTO has_orderid;
  IF has_orderid THEN
    EXECUTE 'SELECT count(*) FROM (SELECT "OrderId" FROM "Sales" WHERE "OrderId" IS NOT NULL GROUP BY 1 HAVING count(*)>1) d' INTO v_cnt;
    res := res || ARRAY[['C07 dup Sales.OrderId', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' duplicate OrderIds', '0']];
  ELSE
    res := res || ARRAY[['C07 dup Sales.OrderId', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'column absent (pre-D1)', 'pre: absent; post: 0 dups']];
  END IF;

  
  SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema='public' AND table_name='StockMovements' AND column_name='Reason') INTO has_reason;
  IF has_reason THEN
    EXECUTE 'SELECT count(*) FROM (SELECT 1 FROM "StockMovements" WHERE "Reason" = 1 AND "EcommerceOrderId" IS NOT NULL GROUP BY "EcommerceOrderId","ProductId","Reason" HAVING count(*)>1) d' INTO v_cnt;
    res := res || ARRAY[['C08 dup StockMovements (EcommerceOrderId,ProductId,Reason) WHERE Reason=1', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' duplicate keys', '0']];
  ELSE
    res := res || ARRAY[['C08 dup StockMovements (EcommerceOrderId,ProductId,Reason) WHERE Reason=1', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'columns absent (pre-D1): new columns default Reason=0, cannot collide', 'pre: absent; post: 0 dups']];
  END IF;

  
  IF to_regclass('public."MercadoPagoOAuthStates"') IS NULL THEN
    res := res || ARRAY[['C09 MercadoPagoOAuthStates', CASE WHEN phase='post' THEN 'FAIL' ELSE 'PASS' END, 'table absent', 'pre: absent; post: present, 0 dups']];
  ELSE
    EXECUTE 'SELECT (SELECT count(*) FROM (SELECT 1 FROM "MercadoPagoOAuthStates" GROUP BY "StateHash" HAVING count(*)>1) a) + (SELECT count(*) FROM (SELECT 1 FROM "MercadoPagoOAuthStates" GROUP BY "TicketHash" HAVING count(*)>1) b)' INTO v_cnt;
    res := res || ARRAY[['C09 MercadoPagoOAuthStates', CASE WHEN phase='pre' THEN 'FAIL' WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END,
      'table present, '||v_cnt||' dup hashes', 'pre: absent; post: present, 0 dups']];
  END IF;

  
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

  
  SELECT count(*), string_agg(c.relname, ', ') INTO v_cnt, v_txt FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid WHERE NOT i.indisvalid OR NOT i.indisready;
  res := res || ARRAY[['C12 invalid indexes', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'none'), '0']];

  
  SELECT count(*) INTO v_cnt FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
   WHERE c.relname IN ('IX_Sales_OrderId','IX_EcommerceOrders_StoreId_AttentionReason','IX_EcommerceOrders_AttentionResolvedBy','IX_StockMovements_EcommerceOrderId_ProductId_Reason') AND i.indisvalid;
  res := res || ARRAY[['C13 D1 indexes valid', CASE WHEN v_cnt = CASE phase WHEN 'post' THEN 4 ELSE 0 END THEN 'PASS'
      WHEN phase='pre' THEN 'INFO' ELSE 'FAIL' END, v_cnt||' of 4', 'pre: 0 (INFO if a job pre-built some); post: 4']];

  
  
  
  
  SELECT count(*) INTO v_cnt FROM pg_locks
   WHERE locktype='advisory' AND objid=7590001 AND granted
     AND database = (SELECT oid FROM pg_database WHERE datname = current_database());
  res := res || ARRAY[['C14 advisory lock 7590001 free', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt||' holders', '0']];
  SELECT count(*) INTO v_cnt FROM pg_stat_progress_create_index p JOIN pg_class c ON c.oid=p.relid WHERE c.relname IN ('Sales','EcommerceOrders','StockMovements','PaymentTransactions');
  res := res || ARRAY[['C15 no CREATE INDEX in progress', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];

  
  SELECT count(*), string_agg(pid||':'||coalesce(usename,'?')||':'||state||':'||date_trunc('second', now()-xact_start), '; ')
    INTO v_cnt, v_txt FROM pg_stat_activity
   WHERE xact_start < now() - interval '1 minute' AND datname = current_database() AND pid <> pg_backend_pid() AND backend_type='client backend';
  res := res || ARRAY[['C16 txns older than 1 min', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, coalesce(v_txt,'none'), '0 (judge by hand right before the window)']];
  
  SELECT count(*) INTO v_cnt FROM pg_stat_activity WHERE state IN ('idle in transaction','idle in transaction (aborted)') AND datname = current_database() AND pid <> pg_backend_pid();
  res := res || ARRAY[['C17 idle in transaction sessions', CASE WHEN v_cnt=0 THEN 'PASS' ELSE 'FAIL' END, v_cnt::text, '0']];

  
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
