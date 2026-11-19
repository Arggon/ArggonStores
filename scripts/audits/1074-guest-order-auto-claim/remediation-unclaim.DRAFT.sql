-- ############################################################################
-- DO NOT RUN WITHOUT GONZALO'S EXPLICIT OK.
-- Draft remediation only for #1074 / #1045. Not approved. Not tested on prod.
-- Prefer: run audit-readonly.sql first, export order_id list, review row-by-row,
-- then run a scoped UPDATE for confirmed mis-claims only.
-- ############################################################################
--
-- Effect: clear EcommerceOrders.CustomerId so the order returns to guest state.
-- Does NOT modify CustomerEmail / address / phone snapshots on the order.
-- Does NOT delete Customers or sessions. Does NOT notify anyone by itself.
--
-- After unclaim, the (possibly attacker) account loses those orders in
-- /api/account/orders. Coordinate customer/merchant notification separately.

\set ON_ERROR_STOP on

\echo 'REFUSING TO RUN: this is a DRAFT. Replace this guard after Gonzalo approves,'
\echo 'and pass -v order_ids as a comma-separated uuid list (see comments).'
DO $$ BEGIN
  RAISE EXCEPTION 'remediation-unclaim.DRAFT.sql blocked: no Gonzalo approval guard cleared';
END $$;

-- Example (after approval — still review the SELECT first):
-- BEGIN;
-- SELECT "Id","StoreId","CustomerId","CustomerEmail","CreatedAt"
-- FROM "EcommerceOrders"
-- WHERE "Id" = ANY (ARRAY[
--   '00000000-0000-0000-0000-000000000000'::uuid
-- ]::uuid[]);
-- UPDATE "EcommerceOrders"
-- SET "CustomerId" = NULL
-- WHERE "Id" = ANY (ARRAY[
--   '00000000-0000-0000-0000-000000000000'::uuid
-- ]::uuid[])
--   AND "CustomerId" IS NOT NULL;
-- -- COMMIT;  -- only after row counts match the review
-- ROLLBACK;
