-- Restore-test verification (ArggonStores Data). READ-ONLY. Run the SAME file on the source (prod) and on
-- the restored scratch server with the same cutoff, then diff the two outputs. They must be identical
-- except: (1) the server/now header line (server_version, server, run_at, timezone, datestyle) and
-- (2) the V4 block (n_live_tup estimates from pg_stat_user_tables — those are planner stats and
-- legitimately differ after a restore; V3 already has exact counts). TimeZone/DateStyle are pinned
-- (UTC, ISO YMD) and printed in that header.
-- Run: psql "$CONN" -X -v ON_ERROR_STOP=1 -v cutoff='2026-10-27 10:00:00+00' -f restore-verify.sql
-- cutoff = the PITR restore time (UTC). Only columns that never change after insert are hashed, and only
-- rows created at or before the cutoff, so later writes on the source don't cause false mismatches.
\set ON_ERROR_STOP on
\if :{?cutoff}
\else
\echo 'set -v cutoff=<restore point, UTC>'
DO $$BEGIN RAISE EXCEPTION 'missing -v cutoff'; END$$;
\endif
BEGIN READ ONLY;
SET LOCAL statement_timeout = '600s';
SET LOCAL lock_timeout = '2s';
-- Pin text rendering so source and copy hash the same bytes whatever the client/server defaults.
SET LOCAL TimeZone = 'UTC';
SET LOCAL DateStyle = 'ISO, YMD';
SET LOCAL IntervalStyle = 'postgres';
SET LOCAL extra_float_digits = 0;
SELECT current_setting('server_version') AS server_version, inet_server_addr() AS server, now() AS run_at, current_setting('TimeZone') AS timezone, current_setting('DateStyle') AS datestyle;  -- differs, ignore in diff
-- V1 migration history (restore must show the pre-D1 state: last = 20261016184042_AddSaleCustomer)
SELECT count(*) AS migrations, max("MigrationId") AS last_migration FROM "__EFMigrationsHistory";
-- V2 invalid indexes (expected 0 rows)
SELECT c.relname AS invalid_index FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid WHERE NOT i.indisvalid OR NOT i.indisready;
-- V3 exact counts + checksums of immutable columns up to the cutoff
SELECT 'Sales' t, count(*) n, md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Total"::text, ',' ORDER BY "Id"),'')) h FROM "Sales" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'EcommerceOrders', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Total"::text, ',' ORDER BY "Id"),'')) FROM "EcommerceOrders" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'PaymentTransactions', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Amount"::text, ',' ORDER BY "Id"),'')) FROM "PaymentTransactions" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'StockMovements', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Quantity"::text, ',' ORDER BY "Id"),'')) FROM "StockMovements" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'WebhookEvents', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "WebhookEvents" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'Products', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "Products" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'Users', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "Users" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'Stores', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "Stores" WHERE "CreatedAt" <= :'cutoff'::timestamptz
ORDER BY 1;
-- V4 estimated rows for every table (sanity only; ignore in the source-vs-restore diff — see header)
SELECT relname, n_live_tup FROM pg_stat_user_tables ORDER BY relname;
-- V5 owners (same as source)
SELECT tableowner, count(*) FROM pg_tables WHERE schemaname='public' GROUP BY 1 ORDER BY 1;
ROLLBACK;
