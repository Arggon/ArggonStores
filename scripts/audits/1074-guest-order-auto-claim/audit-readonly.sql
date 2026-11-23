




























\set ON_ERROR_STOP on

\if :{?window_start}
\else
  \set window_start '2026-09-04T00:00:00Z'
\endif
\if :{?window_end}
\else
  \set window_end '2026-10-29T21:06:11Z'
\endif
\if :{?show_full_email}
\else
  \set show_full_email 0
\endif

SET statement_timeout = '30s';
SET lock_timeout = '5s';

BEGIN TRANSACTION READ ONLY;



SELECT
    o."Id" AS order_id,
    o."StoreId" AS store_id,
    s."Name" AS store_name,
    o."CustomerId" AS claimed_customer_id,
    CASE
        WHEN :'show_full_email' = '1' THEN o."CustomerEmail"
        ELSE
            CASE
                WHEN position('@' IN o."CustomerEmail") > 1 THEN
                    left(split_part(o."CustomerEmail", '@', 1), 1)
                    || '***@'
                    || split_part(o."CustomerEmail", '@', 2)
                WHEN length(o."CustomerEmail") > 0 THEN
                    left(o."CustomerEmail", 1) || '***'
                ELSE o."CustomerEmail"
            END
    END AS order_customer_email,
    CASE
        WHEN :'show_full_email' = '1' THEN c."Email"
        ELSE
            CASE
                WHEN position('@' IN c."Email") > 1 THEN
                    left(split_part(c."Email", '@', 1), 1)
                    || '***@'
                    || split_part(c."Email", '@', 2)
                WHEN length(c."Email") > 0 THEN
                    left(c."Email", 1) || '***'
                ELSE c."Email"
            END
    END AS customer_account_email,
    lower(trim(both FROM o."CustomerEmail")) = lower(trim(both FROM c."Email"))
        AS email_normalized_match,
    o."CustomerEmail" = lower(trim(both FROM c."Email"))
        AS email_exact_normalized_match_required_by_old_lookup,
    
    FALSE AS customer_has_email_verified_column,
    NULL::boolean AS customer_email_verified,
    o."CreatedAt" AS order_created_at,
    c."CreatedAt" AS customer_created_at,
    
    
    c."CreatedAt" AS claimed_at_proxy,
    o."UpdatedAt" AS order_updated_at,
    o."Status" AS order_status,
    o."PaymentStatus" AS order_payment_status,
    (:'show_full_email' = '1') AS full_email_opt_in
FROM "EcommerceOrders" AS o
JOIN "Customers" AS c ON c."Id" = o."CustomerId"
LEFT JOIN "Stores" AS s ON s."Id" = o."StoreId"
WHERE o."CustomerId" IS NOT NULL
  AND o."CreatedAt" < c."CreatedAt"
  AND c."CreatedAt" >= :'window_start'::timestamptz
  AND c."CreatedAt" <= :'window_end'::timestamptz
  AND lower(trim(both FROM o."CustomerEmail")) = lower(trim(both FROM c."Email"))
ORDER BY c."CreatedAt", o."CreatedAt", o."Id";


SELECT
    o."StoreId" AS store_id,
    s."Name" AS store_name,
    count(*)::bigint AS suspect_order_count,
    count(DISTINCT o."CustomerId")::bigint AS distinct_claimed_customers
FROM "EcommerceOrders" AS o
JOIN "Customers" AS c ON c."Id" = o."CustomerId"
LEFT JOIN "Stores" AS s ON s."Id" = o."StoreId"
WHERE o."CustomerId" IS NOT NULL
  AND o."CreatedAt" < c."CreatedAt"
  AND c."CreatedAt" >= :'window_start'::timestamptz
  AND c."CreatedAt" <= :'window_end'::timestamptz
  AND lower(trim(both FROM o."CustomerEmail")) = lower(trim(both FROM c."Email"))
GROUP BY o."StoreId", s."Name"
ORDER BY suspect_order_count DESC, o."StoreId";


SELECT
    count(*)::bigint AS suspect_order_count,
    count(DISTINCT o."CustomerId")::bigint AS distinct_claimed_customers,
    count(DISTINCT o."StoreId")::bigint AS distinct_stores,
    count(DISTINCT o."CustomerId") FILTER (
        WHERE EXISTS (
            SELECT 1
            FROM "EcommerceOrders" AS o2
            WHERE o2."CustomerId" = o."CustomerId"
              AND o2."StoreId" IS DISTINCT FROM o."StoreId"
        )
    )::bigint AS customers_with_orders_in_multiple_stores
FROM "EcommerceOrders" AS o
JOIN "Customers" AS c ON c."Id" = o."CustomerId"
WHERE o."CustomerId" IS NOT NULL
  AND o."CreatedAt" < c."CreatedAt"
  AND c."CreatedAt" >= :'window_start'::timestamptz
  AND c."CreatedAt" <= :'window_end'::timestamptz
  AND lower(trim(both FROM o."CustomerEmail")) = lower(trim(both FROM c."Email"));

ROLLBACK;
