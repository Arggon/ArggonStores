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

-- BACKFILL (option 1, default): delete the sale-side duplicate ("Ecommerce Order {token}")
-- outbound rows of reserved paid orders, keeping the placement ("Order {token} reserved") row,
-- which is what the fixed code writes. StoreInventories is NOT touched (stock was always right).
--
-- Procedure:
--   1. Run 757-stock-movement-double-count.dry-run.sql with the same variables; record the counts.
--   2. In an interactive psql session (see HOW TO RUN), \i this file. It stops before COMMIT
--      with the transaction open: compare "deleted_rows" with the dry run, then type COMMIT; or
--      ROLLBACK;  (never psql -f: it rolls back silently at EOF).
--   3. All stores, one at a time (still requires the OK):
--        for s in $(psql -At -c 'SELECT "Id" FROM "Stores" ORDER BY "Id"'); do
--          psql -v ON_ERROR_STOP=1 -v store_id=$s -v cutoff=... -c '\i 757-stock-movement-double-count.dry-run.sql'
--        done
--      (the read-only dry run is safe non-interactively), then run this backfill per store
--      in an interactive session with \i as above.
--
-- Backup table "StockMovements_757_backup" keeps every deleted row (+ store and time).
-- RESTORE (per store, if needed):
--   INSERT INTO "StockMovements" ("Id","ProductId","StoreId","Quantity","Type","CreatedAt","UserId","Notes")
--   SELECT "Id","ProductId","StoreId","Quantity","Type","CreatedAt","UserId","Notes"
--   FROM "StockMovements_757_backup" WHERE "StoreId" = '<store uuid>'
--   ON CONFLICT ("Id") DO NOTHING;
-- DROP PLAN: keep the backup for 30 days after the last store is backfilled. Drop it on or
--   after that date (target: 30 days after the run; record the actual date in the board task
--   bug-stock-movement-double-count), after a stock-movement report spot check, with:
--   DROP TABLE IF EXISTS "StockMovements_757_backup";

BEGIN;

CREATE TABLE IF NOT EXISTS "StockMovements_757_backup" (
  LIKE "StockMovements" INCLUDING DEFAULTS,
  "BackfilledAt" timestamptz NOT NULL DEFAULT now()
);

-- Block concurrent writes to movement history for the duration (short; one store).
LOCK TABLE "StockMovements" IN SHARE ROW EXCLUSIVE MODE;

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
),
moved AS (
  DELETE FROM "StockMovements" sm
  USING dupes d
  WHERE sm."Id" = d."Id"
    AND sm."StoreId" = :'store_id'::uuid
  RETURNING sm."Id", sm."ProductId", sm."StoreId", sm."Quantity", sm."Type", sm."CreatedAt", sm."UserId", sm."Notes"
)
INSERT INTO "StockMovements_757_backup" ("Id","ProductId","StoreId","Quantity","Type","CreatedAt","UserId","Notes")
SELECT * FROM moved;

SELECT count(*) AS deleted_rows, coalesce(sum("Quantity"), 0) AS deleted_units
FROM "StockMovements_757_backup"
WHERE "StoreId" = :'store_id'::uuid
  AND "BackfilledAt" = now();

\echo 'Compare deleted_rows with the dry run, then COMMIT; or ROLLBACK;'
