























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




BEGIN TRANSACTION READ ONLY;

\echo '=== option1_rows_to_delete ==='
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
