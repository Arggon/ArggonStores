








\set ON_ERROR_STOP on
\if :{?cutoff}
\else
\echo 'set -v cutoff=<restore point, UTC>'
DO $$BEGIN RAISE EXCEPTION 'missing -v cutoff'; END$$;
\endif
BEGIN READ ONLY;
SET LOCAL statement_timeout = '600s';
SET LOCAL lock_timeout = '2s';

SET LOCAL TimeZone = 'UTC';
SET LOCAL DateStyle = 'ISO, YMD';
SET LOCAL IntervalStyle = 'postgres';
SET LOCAL extra_float_digits = 0;
SELECT current_setting('server_version') AS server_version, inet_server_addr() AS server, now() AS run_at, current_setting('TimeZone') AS timezone, current_setting('DateStyle') AS datestyle;  

SELECT count(*) AS migrations, max("MigrationId") AS last_migration FROM "__EFMigrationsHistory";

SELECT c.relname AS invalid_index FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid WHERE NOT i.indisvalid OR NOT i.indisready;

SELECT 'Sales' t, count(*) n, md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Total"::text, ',' ORDER BY "Id"),'')) h FROM "Sales" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'EcommerceOrders', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Total"::text, ',' ORDER BY "Id"),'')) FROM "EcommerceOrders" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'PaymentTransactions', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Amount"::text, ',' ORDER BY "Id"),'')) FROM "PaymentTransactions" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'StockMovements', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text||'|'||"Quantity"::text, ',' ORDER BY "Id"),'')) FROM "StockMovements" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'WebhookEvents', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "WebhookEvents" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'Products', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "Products" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'Users', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "Users" WHERE "CreatedAt" <= :'cutoff'::timestamptz
UNION ALL SELECT 'Stores', count(*), md5(coalesce(string_agg("Id"::text||'|'||"CreatedAt"::text, ',' ORDER BY "Id"),'')) FROM "Stores" WHERE "CreatedAt" <= :'cutoff'::timestamptz
ORDER BY 1;

SELECT relname, n_live_tup FROM pg_stat_user_tables ORDER BY relname;

SELECT tableowner, count(*) FROM pg_tables WHERE schemaname='public' GROUP BY 1 ORDER BY 1;
ROLLBACK;
