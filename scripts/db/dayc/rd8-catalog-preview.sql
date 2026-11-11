-- R-D8 / G-8 hard gate (Data condition 5 for PR-2, RELEASE-PLAN G-8): read-only preview of
-- catalog rows created between the Day A wave and Day B. On Day A the AddCatalogOwnership
-- migration (20261023184432) backfilled Products/Categories; the master app (old code) kept
-- serving, and any product or category it created afterwards sits at the AddCatalogOwnership
-- default (OwnerType = 2, OwnerStoreId IS NULL). A re-run of AddCatalogOwnership.BackfillSql as
-- the migrator is what corrects those rows, so this preview counts the default-state rows a
-- re-run of that backfill would now revisit (the category count can be conservative: the real
-- BackfillSql updates products first, and a category can then cascade):
--   * products still at the default with exactly one active store link (single-linker rule), and
--   * categories still at the default whose active products are all store-owned by one store.
-- Since the Day A backfill left only genuinely Platform rows at the default, any row counted
-- here was created (or re-linked) after that wave. Must be 0 before W3.
--
-- READ-ONLY: a single SELECT, no ANALYZE, no UPDATE, no temp table, no functions.
-- Output: one row, one line, `rd8|catalog_rows|<n>`; the wrapper decides the verdict
-- (dayB-preW3: >0 is NO-GO; dayB-postW3/dayC-run0: INFO only, never a verdict on the rows).
WITH single_linker AS (
    SELECT "ProductId", MIN("StoreId"::text)::uuid AS "StoreId"
    FROM public."StoreProducts"
    WHERE "IsActive"
    GROUP BY "ProductId"
    HAVING COUNT(DISTINCT "StoreId") = 1
),
products_to_backfill AS (
    SELECT p."Id"
    FROM public."Products" p
    JOIN single_linker l ON l."ProductId" = p."Id"
    WHERE p."OwnerType" = 2 AND p."OwnerStoreId" IS NULL
),
categories_to_backfill AS (
    SELECT c."Id"
    FROM public."Categories" c
    WHERE c."OwnerType" = 2 AND c."OwnerStoreId" IS NULL
      AND EXISTS (
          SELECT 1 FROM public."Products" p
          WHERE p."CategoryId" = c."Id" AND p."IsActive"
      )
      AND NOT EXISTS (
          SELECT 1 FROM public."Products" p
          WHERE p."CategoryId" = c."Id" AND p."IsActive"
            AND NOT (p."OwnerType" = 1 AND p."OwnerStoreId" IS NOT NULL)
      )
      AND (
          SELECT COUNT(DISTINCT p."OwnerStoreId") FROM public."Products" p
          WHERE p."CategoryId" = c."Id" AND p."IsActive"
      ) = 1
)
SELECT 'rd8|catalog_rows|' || (
    (SELECT COUNT(*) FROM products_to_backfill) + (SELECT COUNT(*) FROM categories_to_backfill)
);
