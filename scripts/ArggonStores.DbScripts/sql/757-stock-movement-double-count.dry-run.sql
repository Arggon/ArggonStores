-- DO NOT RUN without Gonzalo's OK.
-- Issue #757 / PR #767. Board: ArggonManager/qa-hardening/epic-qa-hardening/story-qa-bug-hunt/bug-stock-movement-double-count.md
-- PostgreSQL. Never run against prod without explicit sign-off; dev first.
-- HOW TO RUN: open an INTERACTIVE psql session with the variables, then run the file with \i:
--   psql -v ON_ERROR_STOP=1 -v store_id=<uuid> -v cutoff='<timestamptz>' "<connection>"
--   => \i scripts/ArggonStores.DbScripts/sql/<this file>
-- The dry-run is READ ONLY (BEGIN TRANSACTION READ ONLY … ROLLBACK) and is safe with
--   `psql -f` for local checks. The companion backfill.sql leaves its transaction open
--   for a manual COMMIT/ROLLBACK; do NOT use `psql -f` for the backfill (it rolls back
--   SILENTLY at end of file).
-- A missing store_id or cutoff raises an error and stops the script (exit code 3 when
--   psql runs non-interactively).
-- Required variables (the script aborts if either is missing):
--   store_id : the single store (tenant) to process, e.g. -v store_id=00000000-0000-0000-0000-000000000000
--   cutoff   : deploy time of the #767 fix (UTC), e.g. -v cutoff='2026-10-30T12:00:00Z'
--              Only rows created strictly before it are considered, so rows written by
--              the fixed code (or by old instances still draining) are never touched.
-- Reports (ids and counts only — no personal data):
--   option 1 (default): sale-side duplicate rows that would be deleted, summary, and
--     stock deltas (StoreInventories always 0 — stock was never wrong; movement history
--     outbound units that would leave the over-count).
--   option 2 (counts only): reservation rows that would be deleted if Gonzalo picks
--     "keep the sale, delete the reservation". Same eligibility as option 1.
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
-- would delete for one store, then a summary, stock deltas, and option-2 counts.
-- Runs in a READ ONLY transaction.
BEGIN TRANSACTION READ ONLY;

\echo '=== option1_rows_to_delete ==='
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

\echo '=== option1_summary ==='
WITH reserved AS (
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

\echo '=== option1_stock_deltas ==='
-- StoreInventories.Stock was always correct (reservation consumed, not double-deducted).
-- The backfill never updates inventories. Movement history outbound over-count shrinks
-- by the deleted sale-row quantities (option 1) or reservation-row quantities (option 2).
WITH reserved AS (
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
SELECT 0::bigint AS store_inventories_stock_delta,
       coalesce(sum("Quantity"), 0) AS movement_history_outbound_units_removed
FROM dupes;

\echo '=== option1_after_if_applied ==='
-- Projected movement-history counts if option-1 backfill deleted the reported dupes.
-- StoreInventories is unchanged (stock_delta 0). after_duplicate_* are 0 by construction.
WITH reserved AS (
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
),
scoped AS (
  SELECT count(*) AS outbound_rows_before,
         coalesce(sum("Quantity"), 0) AS outbound_units_before
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "CreatedAt" < :'cutoff'::timestamptz
),
del AS (
  SELECT count(*) AS duplicate_rows,
         coalesce(sum("Quantity"), 0) AS overcounted_units
  FROM dupes
)
SELECT s.outbound_rows_before,
       s.outbound_units_before,
       d.duplicate_rows AS rows_that_would_be_deleted,
       d.overcounted_units AS units_that_would_be_removed,
       s.outbound_rows_before - d.duplicate_rows AS outbound_rows_after,
       s.outbound_units_before - d.overcounted_units AS outbound_units_after,
       0::bigint AS after_duplicate_rows,
       0::numeric AS after_overcounted_units
FROM scoped s CROSS JOIN del d;

\echo '=== option1_skipped_mismatch_groups ==='
-- Groups skipped because counts/quantities don't match (manual spot check).
WITH reserved AS (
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
)
SELECT g.token AS order_token, g."ProductId", g.sale_rows, g.sale_qty, r.reserved_rows, r.reserved_qty
FROM sale_groups g
JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
WHERE (g.sale_rows <> r.reserved_rows OR g.sale_qty <> r.reserved_qty)
  AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token);

\echo '=== option2_rows_to_delete ==='
-- Option 2: keep the sale rows (cashier UserId), delete the matching reservation rows.
-- Same eligibility as option 1; counts only until Gonzalo picks this option and a
-- separate backfill is written.
WITH reserved AS (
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
  SELECT g.token, g."ProductId"
  FROM sale_groups g
  JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
  WHERE g.sale_rows = r.reserved_rows
    AND g.sale_qty = r.reserved_qty
    AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token)
),
reserved_rows AS (
  SELECT "Id", substring("Notes" FROM '^Order (.+) reserved$') AS token,
         "ProductId", "Quantity", "CreatedAt"
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Order % reserved'
    AND "CreatedAt" < :'cutoff'::timestamptz
),
dupes AS (
  SELECT r.* FROM reserved_rows r
  JOIN eligible e ON e.token = r.token AND e."ProductId" = r."ProductId"
)
SELECT "Id", token AS order_token, "ProductId", "Quantity", "CreatedAt"
FROM dupes
ORDER BY "CreatedAt", token, "ProductId";

\echo '=== option2_summary ==='
WITH reserved AS (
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
  SELECT g.token, g."ProductId"
  FROM sale_groups g
  JOIN reserved r ON r.token = g.token AND r."ProductId" = g."ProductId"
  WHERE g.sale_rows = r.reserved_rows
    AND g.sale_qty = r.reserved_qty
    AND NOT EXISTS (SELECT 1 FROM released_orders x WHERE x.token = g.token)
),
reserved_rows AS (
  SELECT "Id", substring("Notes" FROM '^Order (.+) reserved$') AS token,
         "ProductId", "Quantity", "CreatedAt"
  FROM "StockMovements"
  WHERE "StoreId" = :'store_id'::uuid
    AND "Type" = 1
    AND "Notes" LIKE 'Order % reserved'
    AND "CreatedAt" < :'cutoff'::timestamptz
),
dupes AS (
  SELECT r.* FROM reserved_rows r
  JOIN eligible e ON e.token = r.token AND e."ProductId" = r."ProductId"
)
SELECT count(*) AS duplicate_rows,
       coalesce(sum("Quantity"), 0) AS overcounted_units,
       count(DISTINCT token) AS orders,
       min("CreatedAt") AS first_seen,
       max("CreatedAt") AS last_seen
FROM dupes;

ROLLBACK;
