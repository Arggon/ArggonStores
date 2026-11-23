
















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




























BEGIN;

CREATE TABLE IF NOT EXISTS "StockMovements_757_backup" (
  LIKE "StockMovements" INCLUDING DEFAULTS,
  "BackfilledAt" timestamptz NOT NULL DEFAULT now()
);


LOCK TABLE "StockMovements" IN SHARE ROW EXCLUSIVE MODE;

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
