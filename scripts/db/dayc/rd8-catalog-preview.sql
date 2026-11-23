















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
