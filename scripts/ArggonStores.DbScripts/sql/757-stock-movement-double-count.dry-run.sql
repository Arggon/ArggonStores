-- DO NOT RUN without Gonzalo's OK.
-- Issue #757 / PR #767. Board: ArggonManager/qa-hardening/epic-qa-hardening/story-qa-bug-hunt/bug-stock-movement-double-count.md
-- PostgreSQL. Never run against prod without explicit sign-off; dev first.
-- HOW TO RUN: open an INTERACTIVE psql session with the variables, then run the file with \i:
--   psql -v ON_ERROR_STOP=1 -v store_id=<uuid> -v cutoff='<timestamptz>' "<connection>"
--   => \i scripts/ArggonStores.DbScripts/sql/<this file>
-- WARNING: do NOT use `psql -f` (or stdin). The backfill leaves its transaction open for a
--   manual COMMIT/ROLLBACK, and psql rolls it back SILENTLY at end of file, so -f looks like
--   it worked but changes nothing.
-- A missing store_id or cutoff raises an error and stops the script (exit code 3 when
--   psql runs non-interactively).
-- Required variables (the script aborts if either is missing):
--   store_id : the single store (tenant) to process, e.g. -v store_id=00000000-0000-0000-0000-000000000000
--   cutoff   : deploy time of the #767 fix (UTC), e.g. -v cutoff='2026-10-30T12:00:00Z'
--              Only rows created strictly before it are considered, so rows written by
--              the fixed code (or by old instances still draining) are never touched.
-- To cover every store, run once per store (see loop in the header of the backfill file).
\set ON_ERROR_STOP on
\if :{?store_id}
\else
  \echo 'ERROR: -v store_id=<uuid> is required'
  DO $$ BEGIN RAISE EXCEPTION 'missing required psql variable: store_id'; END $$;
\endif
\if :{?cutoff}
\else
  \echo 'ERROR: -v cutoff=<timestamptz> (post-deploy cutoff) is required'
  DO $$ BEGIN RAISE EXCEPTION 'missing required psql variable: cutoff'; END $$;
\endif

-- DRY RUN (read-only): lists every sale-side duplicate outbound row the backfill
-- would delete for one store, then a summary. Runs in a READ ONLY transaction.
BEGIN TRANSACTION READ ONLY;

WITH reserved AS (
  -- Placement rows: one per order line, written at checkout.
  SELECT substring("Notes" FROM '^Order (.+) reserved$') AS token,
         "ProductId", count(*) AS reserved_rows, sum("Quantity") AS reserved_qty
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Order % reserved'
    AND "CreatedAt" < :'cutoff'::timestamptz
  GROUP BY 1, 2
),
released_orders AS (
  -- Any released reservation (cancel / expiry / payment failure) makes a later
  -- Paid a real second deduction, so the whole order is left alone.
  SELECT DISTINCT substring("Notes" FROM '^Order (.+) reservation released') AS token
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 0
    AND "Notes" LIKE 'Order % reservation released%'
),
sale_rows AS (
  SELECT "Id", substring("Notes" FROM '^Ecommerce Order (.+)$') AS token,
         "ProductId", "Quantity", "CreatedAt"
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Ecommerce Order %'
    AND "CreatedAt" < :'cutoff'::timestamptz
),
sale_groups AS (
  SELECT token, "ProductId", count(*) AS sale_rows, sum("Quantity") AS sale_qty
  FROM sale_rows GROUP BY 1, 2
),
eligible AS (
  -- Aggregated per (order, product): the same product on two lines yields two
  -- reserved and two sale rows. A group is only eligible when row count AND total
  -- quantity match exactly, so nothing beyond the duplicate is ever deleted.
  SELECT g.token, g."ProductId"
  FROM sale_groups g
  JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
  WHERE g.sale_rows = r.reserved_rows
    AND g.sale_qty = r.reserved_qty
    AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token)
),
dupes AS (
  SELECT s.* FROM sale_rows s
  JOIN eligible e ON e.token = s.token AND e."ProductId" = s."ProductId"
)
SELECT "Id", token AS order_token, "ProductId", "Quantity", "CreatedAt"
FROM dupes
ORDER BY "CreatedAt", token, "ProductId";

WITH reserved AS (
  -- Placement rows: one per order line, written at checkout.
  SELECT substring("Notes" FROM '^Order (.+) reserved$') AS token,
         "ProductId", count(*) AS reserved_rows, sum("Quantity") AS reserved_qty
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Order % reserved'
    AND "CreatedAt" < :'cutoff'::timestamptz
  GROUP BY 1, 2
),
released_orders AS (
  -- Any released reservation (cancel / expiry / payment failure) makes a later
  -- Paid a real second deduction, so the whole order is left alone.
  SELECT DISTINCT substring("Notes" FROM '^Order (.+) reservation released') AS token
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 0
    AND "Notes" LIKE 'Order % reservation released%'
),
sale_rows AS (
  SELECT "Id", substring("Notes" FROM '^Ecommerce Order (.+)$') AS token,
         "ProductId", "Quantity", "CreatedAt"
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Ecommerce Order %'
    AND "CreatedAt" < :'cutoff'::timestamptz
),
sale_groups AS (
  SELECT token, "ProductId", count(*) AS sale_rows, sum("Quantity") AS sale_qty
  FROM sale_rows GROUP BY 1, 2
),
eligible AS (
  -- Aggregated per (order, product): the same product on two lines yields two
  -- reserved and two sale rows. A group is only eligible when row count AND total
  -- quantity match exactly, so nothing beyond the duplicate is ever deleted.
  SELECT g.token, g."ProductId"
  FROM sale_groups g
  JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
  WHERE g.sale_rows = r.reserved_rows
    AND g.sale_qty = r.reserved_qty
    AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token)
),
dupes AS (
  SELECT s.* FROM sale_rows s
  JOIN eligible e ON e.token = s.token AND e."ProductId" = s."ProductId"
)
SELECT count(*) AS duplicate_rows,
       coalesce(sum("Quantity"), 0) AS overcounted_units,
       count(DISTINCT token) AS orders,
       min("CreatedAt") AS first_seen,
       max("CreatedAt") AS last_seen
FROM dupes;

-- Groups skipped because counts/quantities don't match (manual spot check).
WITH reserved AS (
  -- Placement rows: one per order line, written at checkout.
  SELECT substring("Notes" FROM '^Order (.+) reserved$') AS token,
         "ProductId", count(*) AS reserved_rows, sum("Quantity") AS reserved_qty
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Order % reserved'
    AND "CreatedAt" < :'cutoff'::timestamptz
  GROUP BY 1, 2
),
released_orders AS (
  -- Any released reservation (cancel / expiry / payment failure) makes a later
  -- Paid a real second deduction, so the whole order is left alone.
  SELECT DISTINCT substring("Notes" FROM '^Order (.+) reservation released') AS token
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 0
    AND "Notes" LIKE 'Order % reservation released%'
),
sale_rows AS (
  SELECT "Id", substring("Notes" FROM '^Ecommerce Order (.+)$') AS token,
         "ProductId", "Quantity", "CreatedAt"
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Ecommerce Order %'
    AND "CreatedAt" < :'cutoff'::timestamptz
),
sale_groups AS (
  SELECT token, "ProductId", count(*) AS sale_rows, sum("Quantity") AS sale_qty
  FROM sale_rows GROUP BY 1, 2
),
eligible AS (
  -- Aggregated per (order, product): the same product on two lines yields two
  -- reserved and two sale rows. A group is only eligible when row count AND total
  -- quantity match exactly, so nothing beyond the duplicate is ever deleted.
  SELECT g.token, g."ProductId"
  FROM sale_groups g
  JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
  WHERE g.sale_rows = r.reserved_rows
    AND g.sale_qty = r.reserved_qty
    AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token)
),
dupes AS (
  SELECT s.* FROM sale_rows s
  JOIN eligible e ON e.token = s.token AND e."ProductId" = s."ProductId"
)
SELECT g.token AS order_token, g."ProductId", g.sale_rows, g.sale_qty, r.reserved_rows, r.reserved_qty
FROM sale_groups g
JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
WHERE (g.sale_rows <> r.reserved_rows OR g.sale_qty <> r.reserved_qty)
  AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token);

ROLLBACK;
